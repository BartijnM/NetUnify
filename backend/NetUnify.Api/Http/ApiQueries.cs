using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NetUnify.Api.Contracts;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

public sealed class ApiQueries(JobDbContextFactory factory, ApiCursor cursor)
{
    public async Task<ApiPage<JobDto>> JobsAsync(string actor, int limit, string? token,
        string? operatorFilter, string? statusFilter, CancellationToken ct)
    {
        ValidateLimit(limit);
        var op = NormalizeOperator(operatorFilter);
        var status = NormalizeStatus(statusFilter);
        var context = JsonSerializer.Serialize(new { limit, op, status });
        var after = cursor.Read(token, "jobs", actor, context);
        await using var db = factory.CreateDbContext();
        var collation = Collation(db);
        var query = db.Jobs.AsNoTracking();
        if (op is not null) query = query.Where(j => j.Operator == op);
        if (status is not null) query = query.Where(j => j.Status == status);
        if (after is not null)
        {
            var id = after.Id;
            query = query.Where(j => j.SubmittedAtUtcTicks < after.At
                || (j.SubmittedAtUtcTicks == after.At
                    && string.Compare(EF.Functions.Collate(j.Id.ToString().ToLower(), collation), id) > 0));
        }
        var rows = await query.OrderByDescending(j => j.SubmittedAtUtcTicks)
            .ThenBy(j => EF.Functions.Collate(j.Id.ToString().ToLower(), collation))
            .Take(limit + 1).ToArrayAsync(ct);
        var items = rows.Take(limit).Select(j => JobResponses.Summary(EfImportJobRepository.ToJob(j))).ToArray();
        var last = rows.Take(limit).LastOrDefault();
        var next = rows.Length > limit ? cursor.Write("jobs", actor, context,
            last!.SubmittedAtUtcTicks, last.Id, after) : null;
        return new(items, next);
    }

    public async Task<ApiPage<ErrorDto>> ErrorsAsync(Guid jobId, string actor, int limit,
        string? token, CancellationToken ct)
    {
        ValidateLimit(limit);
        var context = JsonSerializer.Serialize(new { jobId, limit });
        var after = cursor.Read(token, "errors", actor, context);
        await using var db = factory.CreateDbContext();
        await RequireJobAsync(db, jobId, ct);
        var collation = Collation(db);
        var query = db.Quarantine.AsNoTracking().Where(q => q.JobId == jobId);
        if (after is not null)
        {
            var id = after.Id;
            query = query.Where(q => q.RecordNumber > after.At
                || (q.RecordNumber == after.At
                    && string.Compare(EF.Functions.Collate(q.Id.ToString().ToLower(), collation), id) > 0));
        }
        var rows = await query.OrderBy(q => q.RecordNumber)
            .ThenBy(q => EF.Functions.Collate(q.Id.ToString().ToLower(), collation))
            .Take(limit + 1).ToArrayAsync(ct);
        var items = rows.Take(limit).Select(q => new ErrorDto(q.RecordNumber, q.SourceRecordId, q.ReasonCode)).ToArray();
        var last = rows.Take(limit).LastOrDefault();
        return new(items, rows.Length > limit
            ? cursor.Write("errors", actor, context, last!.RecordNumber, last.Id, after) : null);
    }

    public async Task<ApiPage<AuditDto>> AuditAsync(Guid jobId, string actor, int limit,
        string? token, CancellationToken ct)
    {
        ValidateLimit(limit);
        var context = JsonSerializer.Serialize(new { jobId, limit });
        var after = cursor.Read(token, "audit", actor, context);
        await using var db = factory.CreateDbContext();
        await RequireJobAsync(db, jobId, ct);
        var collation = Collation(db);
        var query = db.Audit.AsNoTracking().Where(a => a.JobId == jobId);
        if (after is not null)
        {
            var id = after.Id;
            query = query.Where(a => a.AtUtcTicks > after.At || (a.AtUtcTicks == after.At
                && string.Compare(EF.Functions.Collate(a.Id.ToString().ToLower(), collation), id) > 0));
        }
        var rows = await query.OrderBy(a => a.AtUtcTicks)
            .ThenBy(a => EF.Functions.Collate(a.Id.ToString().ToLower(), collation))
            .Take(limit + 1).ToArrayAsync(ct);
        var items = rows.Take(limit).Select(a => new AuditDto(a.Id,
            new DateTimeOffset(a.AtUtcTicks, TimeSpan.Zero), a.EventType, a.ActorId,
            a.FromStatus is null ? null : JobResponses.Status(a.FromStatus.Value),
            JobResponses.Status(a.ToStatus), a.ErrorCode, a.TraceId)).ToArray();
        var last = rows.Take(limit).LastOrDefault();
        return new(items, rows.Length > limit
            ? cursor.Write("audit", actor, context, last!.AtUtcTicks, last.Id, after) : null);
    }

    private static async Task RequireJobAsync(NetUnifyDbContext db, Guid id, CancellationToken ct)
    {
        if (!await db.Jobs.AnyAsync(j => j.Id == id, ct)) throw new ApiException(404, "JOB_NOT_FOUND");
    }

    private static string Collation(NetUnifyDbContext db) =>
        db.Database.IsSqlServer() ? "Latin1_General_100_BIN2" : "BINARY";

    private static void ValidateLimit(int limit)
    {
        if (limit is < 1 or > 200) throw new ApiException(400, "INVALID_REQUEST");
    }

    private static string? NormalizeOperator(string? op) => op is null ? null
        : ImportSourceProfile.All.Select(p => p.Operator).FirstOrDefault(
            value => value.Equals(op, StringComparison.OrdinalIgnoreCase))
          ?? throw new ApiException(400, "INVALID_REQUEST");

    private static ImportJobStatus? NormalizeStatus(string? status)
    {
        if (status is null) return null;
        foreach (var value in Enum.GetValues<ImportJobStatus>())
            if (value.ToString().Equals(status, StringComparison.OrdinalIgnoreCase)) return value;
        throw new ApiException(400, "INVALID_REQUEST");
    }
}
