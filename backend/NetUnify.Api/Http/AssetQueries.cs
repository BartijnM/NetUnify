using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

/// <summary>Een gekozen (gepubliceerde of expliciet historische) datasetsnapshot met jobcontext.</summary>
public sealed record SelectedSnapshot(
    Guid SnapshotId, Guid JobId, string SourceProfile, string Operator, string VoltageClass,
    string MappingVersion, string SourceDataset, string SelectionJson,
    DateTimeOffset RetrievedAt, DateTimeOffset? SourceDate, DateTimeOffset PublishedAt,
    string? QualityJson, long? Read, long? Accepted, long? Quarantined, bool Current)
{
    public object Describe() => new
    {
        SnapshotId, JobId, SourceProfile, Operator, VoltageClass, MappingVersion, SourceDataset,
        selection = JobResponses.Selection(SelectionJson), RetrievedAt, SourceDate, PublishedAt, Current
    };
}

public sealed record AssetPageResult(object FeatureCollection, string? NextCursor);

/// <summary>
/// Leest gepubliceerde assets versievast. Bij de eerste pagina wordt de versievector vastgelegd;
/// vervolgpagina's gebruiken uitsluitend de snapshot-ID's uit de beschermde cursor.
/// </summary>
public sealed class AssetQueries(JobDbContextFactory factory, ApiCursor cursor)
{
    public const int DefaultLimit = 100;
    private const int MaxLimit = 1000;
    private const int ScanBatch = 256;

    public async Task<AssetPageResult> AssetsAsync(string actor, int limit, string? token,
        AssetFilters filters, CancellationToken ct)
    {
        if (limit is < 1 or > MaxLimit) throw new ApiException(400, "INVALID_REQUEST");
        var context = filters.CursorContext(limit);
        var after = cursor.Read(token, "assets", actor, context);
        await using var db = factory.CreateDbContext();

        IReadOnlyList<SelectedSnapshot> snapshots;
        if (after is null) snapshots = await SelectSnapshotsAsync(db, filters, ct);
        else
        {
            if (after.Snapshots is null) throw new ApiException(400, "INVALID_CURSOR");
            var pinned = after.Snapshots.Select(id => Guid.ParseExact(id, "D")).ToArray();
            snapshots = await LoadSnapshotsAsync(db, pinned, ct);
            if (snapshots.Count != pinned.Distinct().Count()) throw new ApiException(400, "INVALID_CURSOR");
        }

        var area = filters.Bbox?.ToRdPolygon();
        var snapshotIds = snapshots.Select(s => s.SnapshotId).ToArray();
        var mapping = snapshots.ToDictionary(s => s.SnapshotId, s => s.MappingVersion);
        var collation = Collation(db);
        var page = new List<(AssetEntity Row, MultiLineString Geometry)>();
        var more = false;
        var scanAfter = after?.Id;
        while (snapshotIds.Length > 0 && !more)
        {
            var query = FilteredAssets(db, snapshotIds, filters, area);
            if (scanAfter is not null)
            {
                var id = scanAfter;
                query = query.Where(a =>
                    string.Compare(EF.Functions.Collate(a.Id.ToString().ToLower(), collation), id) > 0);
            }
            var batch = await query
                .OrderBy(a => EF.Functions.Collate(a.Id.ToString().ToLower(), collation))
                .Take(ScanBatch).ToArrayAsync(ct);
            foreach (var row in batch)
            {
                var geometry = ReadGeometry(row);
                if (area is not null && !geometry.Intersects(area)) continue;
                if (page.Count == limit) { more = true; break; }
                page.Add((row, geometry));
            }
            if (batch.Length < ScanBatch) break;
            scanAfter = batch[^1].Id.ToString("D").ToLowerInvariant();
        }

        var next = more
            ? cursor.Write("assets", actor, context, 0, page[^1].Row.Id, after, snapshotIds)
            : null;
        var features = page.Select(item => JobExports.Feature(ToAsset(item.Row, item.Geometry),
            mapping[item.Row.SnapshotId])).ToArray();
        return new AssetPageResult(new
        {
            type = "FeatureCollection",
            metadata = new
            {
                crs = "EPSG:4326",
                geometry = "full",
                bboxMode = filters.Bbox is null ? null : "intersects",
                limit,
                returned = features.Length,
                nextCursor = next,
                filters = filters.Describe(),
                snapshots = snapshots.Select(s => s.Describe()).ToArray()
            },
            features
        }, next);
    }

    public async Task<InsightsDto> InsightsAsync(AssetFilters filters, CancellationToken ct)
    {
        await using var db = factory.CreateDbContext();
        var snapshots = await SelectSnapshotsAsync(db, filters, ct);
        var ids = snapshots.Select(s => s.SnapshotId).ToArray();
        var rows = ids.Length == 0 ? Array.Empty<AssetEntity>()
            : await db.Assets.AsNoTracking().Where(a => ids.Contains(a.SnapshotId)).ToArrayAsync(ct);
        var reasons = ids.Length == 0 ? []
            : await db.Quarantine.AsNoTracking().Where(q => ids.Contains(q.SnapshotId))
                .GroupBy(q => new { q.SnapshotId, q.ReasonCode })
                .Select(g => new { g.Key.SnapshotId, g.Key.ReasonCode, Count = g.LongCount() })
                .ToArrayAsync(ct);
        var area = filters.Bbox?.ToRdPolygon();
        var assets = rows.Select(row => (Row: row, Geometry: ReadGeometry(row))).ToArray();
        var selected = assets.Where(a => (filters.Material is null || a.Row.Material == filters.Material)
            && (area is null || a.Geometry.Intersects(area))).ToArray();

        return InsightCalculator.Build(filters, snapshots,
            assets.Select(a => a.Row).ToArray(),
            reasons.Select(r => (r.SnapshotId, r.ReasonCode, r.Count)).ToArray(),
            selected, area);
    }

    private static IQueryable<AssetEntity> FilteredAssets(NetUnifyDbContext db, Guid[] snapshotIds,
        AssetFilters filters, Polygon? area)
    {
        var query = db.Assets.AsNoTracking().Where(a => snapshotIds.Contains(a.SnapshotId));
        if (filters.Material is not null)
        {
            var material = filters.Material;
            query = query.Where(a => a.Material == material);
        }
        if (area is not null)
        {
            // Envelopkandidaten in de database; de precieze intersects-test volgt in NetTopologySuite.
            var e = area.EnvelopeInternal;
            double minX = e.MinX, minY = e.MinY, maxX = e.MaxX, maxY = e.MaxY;
            query = query.Where(a => a.MaxX >= minX && a.MinX <= maxX && a.MaxY >= minY && a.MinY <= maxY);
        }
        return query;
    }

    /// <summary>
    /// Kiest de huidige publicatie per bronprofiel, of de snapshot van één expliciete
    /// geslaagde poging. Operator en spanningsklasse zijn profielkenmerken en beperken de keuze.
    /// </summary>
    private static async Task<IReadOnlyList<SelectedSnapshot>> SelectSnapshotsAsync(
        NetUnifyDbContext db, AssetFilters filters, CancellationToken ct)
    {
        Guid[] ids;
        if (filters.JobId is { } jobId)
        {
            var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == jobId, ct)
                ?? throw new ApiException(404, "JOB_NOT_FOUND");
            if (job.Status != ImportJobStatus.Succeeded) throw new ApiException(409, "RESULT_NOT_AVAILABLE");
            ids = await db.Snapshots.AsNoTracking().Where(s => s.JobId == jobId).Select(s => s.Id).ToArrayAsync(ct);
        }
        else ids = await db.PublishedDatasets.AsNoTracking().Select(p => p.SnapshotId).ToArrayAsync(ct);
        var loaded = await LoadSnapshotsAsync(db, ids, ct);
        return loaded.Where(s => (filters.Operator is null || s.Operator == filters.Operator)
            && (filters.VoltageClass is null || s.VoltageClass == filters.VoltageClass)).ToArray();
    }

    private static async Task<IReadOnlyList<SelectedSnapshot>> LoadSnapshotsAsync(
        NetUnifyDbContext db, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var rows = await (from s in db.Snapshots.AsNoTracking()
            join j in db.Jobs.AsNoTracking() on s.JobId equals j.Id
            where ids.Contains(s.Id)
            select new { Snapshot = s, Job = j }).ToArrayAsync(ct);
        var current = (await db.PublishedDatasets.AsNoTracking().Select(p => p.SnapshotId).ToArrayAsync(ct))
            .ToHashSet();
        return rows.Where(r => r.Job.Status == ImportJobStatus.Succeeded)
            .Select(r => new SelectedSnapshot(r.Snapshot.Id, r.Job.Id, r.Snapshot.SourceProfile,
                r.Job.Operator, ImportSourceProfile.Get(r.Snapshot.SourceProfile).VoltageClass,
                r.Snapshot.MappingVersion, r.Snapshot.SourceDataset, r.Job.SelectionJson,
                Time(r.Snapshot.RetrievedAtUtcTicks),
                r.Snapshot.SourceDateUtcTicks is null ? null : Time(r.Snapshot.SourceDateUtcTicks.Value),
                Time(r.Snapshot.PublishedAtUtcTicks), r.Snapshot.QualityJson,
                r.Job.Read, r.Job.Accepted, r.Job.Quarantined, current.Contains(r.Snapshot.Id)))
            .OrderBy(s => s.SourceProfile, StringComparer.Ordinal).ThenBy(s => s.PublishedAt)
            .ToArray();
    }

    /// <summary>Leest een onafhankelijke kopie; de opgeslagen WKB wordt nooit gewijzigd.</summary>
    internal static MultiLineString ReadGeometry(AssetEntity row)
    {
        var geometry = new WKBReader().Read(row.GeometryWkb) as MultiLineString
            ?? throw new InvalidOperationException("Stored geometry is not a MultiLineString.");
        geometry.SRID = row.Srid;
        return geometry;
    }

    private static Asset ToAsset(AssetEntity a, MultiLineString geometry) => new(a.Id, a.Operator,
        a.SourceDataset, a.SourceRecordId, a.Discipline, a.AssetType, a.VoltageClass, a.VoltageKv,
        a.Material, geometry, a.JobId);

    private static string Collation(NetUnifyDbContext db) =>
        db.Database.IsSqlServer() ? "Latin1_General_100_BIN2" : "BINARY";

    private static DateTimeOffset Time(long ticks) => new(ticks, TimeSpan.Zero);

    internal static ImportQualityCounters? Quality(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<ImportQualityCounters>(json);
}
