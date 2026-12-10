using NetUnify.Api.Models;
using NetUnify.Api.Storage;

namespace NetUnify.Api.Services;

public sealed class ImportJobService
{
    private readonly InMemoryImportJobStore _store;

    public ImportJobService(InMemoryImportJobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public ImportJob Create(
        string operatorName,
        string dataset,
        DateTimeOffset submittedAt)
    {
        var job = new ImportJob(operatorName, dataset, submittedAt);

        if (!_store.TryAdd(job))
        {
            throw new InvalidOperationException(
                "De nieuwe job kon niet worden opgeslagen.");
        }

        return job;
    }

    public ImportJob? GetById(Guid jobId)
    {
        return _store.GetById(jobId);
    }

    public bool TryStart(Guid jobId, DateTimeOffset startedAt)
    {
        return _store.TryStart(jobId, startedAt);
    }

    public bool TryComplete(ImportResult result, DateTimeOffset finishedAt)
    {
        return _store.TryComplete(result, finishedAt);
    }

    public ImportResult? GetResult(Guid jobId)
    {
        return _store.GetResult(jobId);
    }
}