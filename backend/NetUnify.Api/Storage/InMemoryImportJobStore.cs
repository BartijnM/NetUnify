using System.Collections.Concurrent;
using NetUnify.Api.Models;

namespace NetUnify.Api.Storage;

public sealed class InMemoryImportJobStore
{
    private readonly ConcurrentDictionary<Guid, ImportJob> _jobs = new();
    private readonly object _stateLock = new();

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
}