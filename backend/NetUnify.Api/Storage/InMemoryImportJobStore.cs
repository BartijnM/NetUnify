using System.Collections.Concurrent;
using NetUnify.Api.Models;

namespace NetUnify.Api.Storage;

public sealed class InMemoryImportJobStore
{
    private readonly ConcurrentDictionary<Guid, ImportJob> _jobs = new();
    private readonly object _stateLock = new();
    private readonly Dictionary<Guid, ImportResult> _results = new();

    public bool TryAdd(ImportJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        return _jobs.TryAdd(job.JobId, job);

    }

    public ImportJob? GetById(Guid jobId)
    {
        return _jobs.TryGetValue(jobId, out var job)
            ? job
            : null;
    }

    public bool TryStart(Guid jobId, DateTimeOffset startedAt)
    {
        lock (_stateLock)
        {
            if (!_jobs.TryGetValue(jobId, out var job)
                || job.Status != ImportJobStatus.Queued)
            {
                return false;
            }

            job.Start(startedAt);
            return true;
        }
    }

    public bool TryComplete(ImportResult result, DateTimeOffset finishedAt)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(result.Assets);
        ArgumentNullException.ThrowIfNull(result.Quarantine);
        ArgumentException.ThrowIfNullOrWhiteSpace(result.MappingVersion);

        lock (_stateLock)
        {
            if (!_jobs.TryGetValue(result.JobId, out var job)
                || job.Status != ImportJobStatus.Running)
            {
                return false;
            }

            if (result.Read < 0
                || result.Read != (long)result.Assets.Count
                    + result.Quarantine.Count)
            {
                throw new ArgumentException(
                    "De resultaattellingen moeten sluiten.",
                    nameof(result));
            }

            if (result.Assets.Any(asset => asset.JobId != result.JobId)
                || result.Quarantine.Any(error => error.JobId != result.JobId))
            {
                throw new ArgumentException(
                    "Alle resultaatrecords moeten bij deze job horen.",
                    nameof(result));
            }

            job.Succeed(finishedAt);
            _results.Add(result.JobId, result);

            return true;
        }
    }

    public ImportResult? GetResult(Guid jobId)
    {
        lock (_stateLock)
        {
            return _results.TryGetValue(jobId, out var result)
                ? result
                : null;
        }
    }
}