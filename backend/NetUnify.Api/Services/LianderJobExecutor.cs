using NetUnify.Api.Connectors;
using NetUnify.Api.Models;

namespace NetUnify.Api.Services;

public sealed class LianderJobExecutor
{
    private readonly LianderConnector _connector;

    public LianderJobExecutor(LianderConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _connector = connector;
    }

    public async Task<ImportResult> ExecuteAsync(
        ImportJob job,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Operator != "Liander"
            || job.Dataset != "Liander_Open_Data_Elektra/112")
        {
            throw new ArgumentException(
                "Deze uitvoerder ondersteunt alleen de Liander-LS-selectie.",
                nameof(job));
        }

        if (job.Status != ImportJobStatus.Running)
        {
            throw new InvalidOperationException(
                "De job moet vóór uitvoering zijn geclaimd.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var features = await _connector.GetFeaturesAsync(
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var result = LianderImportProcessor.Process(
            features, job.JobId, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        return result;
    }
}
