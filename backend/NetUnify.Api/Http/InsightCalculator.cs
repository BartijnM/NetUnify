using System.Text.Json;
using NetTopologySuite.Geometries;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

public sealed record InsightNoteDto(string Field, string Code);
public sealed record CountDto(string? Value, long Count, double? Percent);
public sealed record VoltageKvCountDto(double? VoltageKv, long Count, double? Percent);
public sealed record ReasonCountDto(string ReasonCode, long Count);

/// <summary>Kwaliteit van de volledige import van één snapshot; los van kaartbbox en materiaalfilter.</summary>
public sealed record ImportQualityDto(
    Guid SnapshotId, Guid JobId, string SourceProfile, string Operator,
    long? Read, long? Accepted, long? Quarantined, double? AcceptedPercent, double? QuarantinedPercent,
    IReadOnlyList<ReasonCountDto> QuarantineReasons,
    long? SourceIdsPresent, double? SourceIdsPresentPercent,
    long? ExtraDuplicateOccurrences, long? DuplicateRejectedRecords,
    long? GeometriesUsable, double? GeometriesUsablePercent,
    long KnownVoltageKv, double? KnownVoltageKvPercent, long KnownMaterial, double? KnownMaterialPercent,
    IReadOnlyList<InsightNoteDto> Notes);

/// <summary>Aantallen en mix van de gekozen geaccepteerde assets na alle leesfilters.</summary>
public sealed record SelectionDto(
    long AssetCount, double FullGeometryLengthMeters,
    IReadOnlyList<CountDto> Operators, IReadOnlyList<CountDto> VoltageClasses,
    IReadOnlyList<VoltageKvCountDto> VoltageKv, IReadOnlyList<CountDto> Materials,
    IReadOnlyList<InsightNoteDto> Notes);

public sealed record DensityAreaDto(string Kind, string Crs, double[] SourceBbox, double[]? RequestBbox);
public sealed record DensityValueDto(
    Guid? SnapshotId, string? SourceProfile, double? ClippedLengthMeters, double? AreaKm2,
    double? MetersPerKm2, DensityAreaDto? Area, string? NullReason);
public sealed record DensityDto(DensityValueDto Combined, IReadOnlyList<DensityValueDto> BySource);

public sealed record InsightsDto(
    object Filters, IReadOnlyList<object> Snapshots, IReadOnlyList<ImportQualityDto> ImportQuality,
    SelectionDto Selection, DensityDto Density, IReadOnlyList<string> Notes);

/// <summary>
/// Pure berekening van inzichten. Onbekend of niet gemeten blijft null; een noemer van nul geeft null.
/// Dichtheid gebruikt alleen een geknipte RD-kopie binnen een expliciet analysegebied.
/// </summary>
public static class InsightCalculator
{
    public static InsightsDto Build(AssetFilters filters, IReadOnlyList<SelectedSnapshot> snapshots,
        IReadOnlyList<AssetEntity> allAssets,
        IReadOnlyList<(Guid SnapshotId, string ReasonCode, long Count)> reasons,
        IReadOnlyList<(AssetEntity Row, MultiLineString Geometry)> selected, Polygon? requestArea)
    {
        var quality = snapshots.Select(s => Quality(s,
            allAssets.Where(a => a.SnapshotId == s.SnapshotId).ToArray(),
            reasons.Where(r => r.SnapshotId == s.SnapshotId)
                .Select(r => new ReasonCountDto(r.ReasonCode, r.Count))
                .OrderBy(r => r.ReasonCode, StringComparer.Ordinal).ToArray())).ToArray();

        var bySource = snapshots.Select(s => Density(s,
            selected.Where(a => a.Row.SnapshotId == s.SnapshotId).Select(a => a.Geometry).ToArray(),
            filters.Bbox, requestArea)).ToArray();
        var combined = snapshots.Count switch
        {
            0 => new DensityValueDto(null, null, null, null, null, null, "NO_SNAPSHOT"),
            1 => bySource[0],
            _ => new DensityValueDto(null, null, null, null, null, null, "MULTIPLE_SOURCE_AREAS")
        };

        var notes = new List<string>();
        if (snapshots.Count == 0) notes.Add("NO_PUBLISHED_SNAPSHOT");
        if (snapshots.Count > 1) notes.Add("SELECTIONS_NOT_COMPARABLE");
        // Een vaste selectie en een gebied van dezelfde netbeheerder kunnen dezelfde kabels bevatten.
        if (snapshots.GroupBy(s => s.Operator).Any(g => g.Count() > 1)) notes.Add("SELECTIONS_MAY_OVERLAP");
        if (filters.Bbox is not null || filters.Material is not null)
            notes.Add("IMPORT_QUALITY_COVERS_FULL_IMPORT");

        return new InsightsDto(filters.Describe(), snapshots.Select(s => s.Describe()).ToArray(),
            quality, Selection(selected, filters), new DensityDto(combined, bySource), notes);
    }

    public static double? Percent(long part, long? total) =>
        total is > 0 ? Math.Round(part * 100.0 / total.Value, 2) : null;

    private static ImportQualityDto Quality(SelectedSnapshot s, AssetEntity[] assets,
        IReadOnlyList<ReasonCountDto> reasons)
    {
        var counters = AssetQueries.Quality(s.QualityJson);
        var notes = new List<InsightNoteDto>();
        long accepted = assets.Length;
        var knownKv = assets.LongCount(a => a.VoltageKv is not null);
        var knownMaterial = assets.LongCount(a => a.Material is not null);

        void Missing(string field, object? value, string code = "NOT_MEASURED")
        {
            if (value is null) notes.Add(new(field, code));
        }

        Missing("sourceIdsPresent", counters?.SourceIdsPresent);
        Missing("extraDuplicateOccurrences", counters?.ExtraDuplicateOccurrences);
        Missing("duplicateRejectedRecords", counters?.DuplicateRejectedRecords);
        // Geometrische bruikbaarheid wordt niet afgeleid uit quarantainecodes.
        Missing("geometriesUsable", counters?.GeometriesUsable);
        var readZero = s.Read is not > 0;
        var acceptedPercent = Percent(s.Accepted ?? 0, s.Read);
        var quarantinedPercent = Percent(s.Quarantined ?? 0, s.Read);
        if (readZero)
        {
            notes.Add(new("acceptedPercent", "ZERO_DENOMINATOR"));
            notes.Add(new("quarantinedPercent", "ZERO_DENOMINATOR"));
        }
        double? idsPercent = null, geometryPercent = null;
        if (counters?.SourceIdsPresent is { } ids)
        {
            idsPercent = Percent(ids, s.Read);
            if (readZero) notes.Add(new("sourceIdsPresentPercent", "ZERO_DENOMINATOR"));
        }
        else notes.Add(new("sourceIdsPresentPercent", "NOT_MEASURED"));
        if (counters?.GeometriesUsable is { } usable)
        {
            geometryPercent = Percent(usable, s.Read);
            if (readZero) notes.Add(new("geometriesUsablePercent", "ZERO_DENOMINATOR"));
        }
        else notes.Add(new("geometriesUsablePercent", "NOT_MEASURED"));
        if (accepted == 0)
        {
            notes.Add(new("knownVoltageKvPercent", "ZERO_DENOMINATOR"));
            notes.Add(new("knownMaterialPercent", "ZERO_DENOMINATOR"));
        }

        return new ImportQualityDto(s.SnapshotId, s.JobId, s.SourceProfile, s.Operator,
            s.Read, s.Accepted, s.Quarantined, acceptedPercent, quarantinedPercent, reasons,
            counters?.SourceIdsPresent, idsPercent, counters?.ExtraDuplicateOccurrences,
            counters?.DuplicateRejectedRecords, counters?.GeometriesUsable, geometryPercent,
            knownKv, Percent(knownKv, accepted), knownMaterial, Percent(knownMaterial, accepted), notes);
    }

    private static SelectionDto Selection(IReadOnlyList<(AssetEntity Row, MultiLineString Geometry)> selected,
        AssetFilters filters)
    {
        long total = selected.Count;
        var notes = new List<InsightNoteDto>();
        if (total == 0) notes.Add(new("percent", "ZERO_DENOMINATOR"));
        if (filters.Material is not null) notes.Add(new("materials", "MATERIAL_FILTER_EXCLUDES_UNKNOWN"));

        IReadOnlyList<CountDto> Mix(Func<AssetEntity, string?> key) => selected
            .GroupBy(a => key(a.Row))
            .Select(g => new CountDto(g.Key, g.LongCount(), Percent(g.LongCount(), total)))
            .OrderBy(c => c.Value is null).ThenByDescending(c => c.Count)
            .ThenBy(c => c.Value, StringComparer.Ordinal).ToArray();

        var kv = selected.GroupBy(a => a.Row.VoltageKv)
            .Select(g => new VoltageKvCountDto(g.Key, g.LongCount(), Percent(g.LongCount(), total)))
            .OrderBy(c => c.VoltageKv is null).ThenBy(c => c.VoltageKv).ToArray();

        return new SelectionDto(total, Math.Round(selected.Sum(a => a.Geometry.Length), 2),
            Mix(a => a.Operator), Mix(a => a.VoltageClass), kv, Mix(a => a.Material), notes);
    }

    private static DensityValueDto Density(SelectedSnapshot snapshot, IReadOnlyList<MultiLineString> geometries,
        Wgs84Bbox? bbox, Polygon? requestArea)
    {
        var source = SourceArea(snapshot.SelectionJson);
        if (source is null)
            return new(snapshot.SnapshotId, snapshot.SourceProfile, null, null, null, null, "NO_ANALYSIS_AREA");
        var (sourcePolygon, sourceBbox) = source.Value;
        var definition = new DensityAreaDto(requestArea is null ? "sourceSelection" : "sourceSelectionWithinRequestBbox",
            "EPSG:28992", sourceBbox, bbox?.ToArray());
        var area = requestArea is null ? sourcePolygon : sourcePolygon.Intersection(requestArea);
        if (area.IsEmpty || area.Area <= 0)
            return new(snapshot.SnapshotId, snapshot.SourceProfile, null, null, null, definition,
                "AREA_OUTSIDE_SOURCE_SELECTION");
        // Alleen een kopie wordt geknipt; de opgeslagen en geëxporteerde geometrie blijft volledig.
        var length = geometries.Sum(g => g.Intersection(area).Length);
        var km2 = area.Area / 1_000_000d;
        return new(snapshot.SnapshotId, snapshot.SourceProfile, Math.Round(length, 2), Math.Round(km2, 6),
            Math.Round(length / km2, 2), definition, null);
    }

    /// <summary>Vaste RD-bronselectie als analysegebied; Stedin (zonder bbox) heeft er geen.</summary>
    internal static (Polygon Polygon, double[] Bbox)? SourceArea(string selectionJson)
    {
        using var doc = JsonDocument.Parse(selectionJson);
        var root = doc.RootElement;
        if (!root.TryGetProperty("kind", out var kind) || kind.GetString() != "bbox"
            || !root.TryGetProperty("crs", out var crs) || crs.GetString() != "EPSG:28992"
            || !root.TryGetProperty("bbox", out var box) || box.ValueKind != JsonValueKind.Array
            || box.GetArrayLength() != 4)
            return null;
        var values = box.EnumerateArray().Select(v => v.GetDouble()).ToArray();
        if (values.Any(v => !double.IsFinite(v)) || values[0] >= values[2] || values[1] >= values[3]) return null;
        var factory = NetTopologySuite.NtsGeometryServices.Instance.CreateGeometryFactory(srid: 28992);
        var polygon = (Polygon)factory.ToGeometry(new Envelope(values[0], values[2], values[1], values[3]));
        return (polygon, values);
    }
}
