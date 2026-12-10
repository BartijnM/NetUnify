using System.Text.Json;
using NetUnify.Api.Connectors;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Services;

namespace NetUnify.Api.Execution;

public sealed class SourceImportExecutor(
    LianderConnector liander, EnexisConnector enexis, StedinConnector stedin,
    ImportWorkerOptions options, TimeProvider clock) : IImportSourceExecutor
{
    public async Task<ImportExecutionResult> ExecuteAsync(StoredImportJob job,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        var profile = ImportSourceProfile.Get(job.SourceProfile);
        if (job.Status != ImportJobStatus.Running)
            throw new InvalidOperationException("Claim the job before execution.");
        if (job.MappingVersion != profile.MappingVersion)
            throw new ImportExecutionException("MAPPING_VERSION_UNSUPPORTED");
        if (job.Operator != profile.Operator || job.Dataset != profile.Dataset
            || job.SelectionJson != profile.SelectionJson || job.Discipline != profile.Discipline)
            throw new ImportExecutionException("SOURCE_UNAVAILABLE");

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            ImportResult result;
            var dataset = profile.Dataset;
            DateTimeOffset retrievedAt;
            if (profile.Key == "stedin-mv-sample")
            {
                if (string.IsNullOrWhiteSpace(options.StedinShapefilePath))
                    throw new ImportExecutionException("SOURCE_FILES_MISSING");
                // Deny writes/replacements while hashing AND reading this version on the local Windows demo.
                var handles = new List<FileStream>();
                try
                {
                    foreach (var extension in new[] { ".shp", ".shx", ".dbf", ".prj", ".cpg" })
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        handles.Add(new FileStream(Path.ChangeExtension(options.StedinShapefilePath, extension),
                            FileMode.Open, FileAccess.Read, FileShare.Read));
                    }
                    var snapshot = await stedin.GetSnapshotIdAsync(options.StedinShapefilePath, cancellationToken);
                    var records = stedin.ReadSample(options.StedinShapefilePath, cancellationToken);
                    retrievedAt = clock.GetUtcNow();
                    dataset += "/" + snapshot;
                    result = StedinImportProcessor.Process(records, snapshot, job.JobId, cancellationToken);
                }
                finally
                {
                    foreach (var handle in handles) handle.Dispose();
                }
            }
            else
            {
                using var timeout = new CancellationTokenSource(
                    TimeSpan.FromSeconds(options.SourceHttpTimeoutSeconds), clock);
                using var source = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken, timeout.Token);
                JsonElement features;
                try
                {
                    features = profile.Key == "liander-lv-sample"
                        ? await liander.GetFeaturesAsync(source.Token)
                        : (await enexis.GetResponseAsync(source.Token)).GetProperty("features");
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new ImportExecutionException("SOURCE_HTTP_ERROR");
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (features.GetArrayLength() > profile.RecordLimit)
                    throw new ImportExecutionException("SOURCE_INVALID_RESPONSE");
                retrievedAt = clock.GetUtcNow();
                result = profile.Key == "liander-lv-sample"
                    ? LianderImportProcessor.Process(features, job.JobId, cancellationToken)
                    : EnexisImportProcessor.Process(features, job.JobId, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var duplicates = result.Quarantine.Where(q => q.ReasonCode == "SOURCE_ID_DUPLICATE").ToArray();
            var quality = new ImportQualityCounters(
                SourceIdsPresent: result.Assets.Count + result.Quarantine.Count(q => q.SourceRecordId is not null),
                ExtraDuplicateOccurrences: duplicates.GroupBy(q => q.SourceRecordId).Sum(g => (long)g.Count() - 1),
                DuplicateRejectedRecords: duplicates.Length,
                GeometriesUsable: null); // Duplicate rejection precedes geometry checks; do not infer missing measurements.
            return new(result, new SnapshotMetadata(dataset, retrievedAt, Quality: quality));
        }
        catch (OperationCanceledException) { throw; }
        catch (ImportExecutionException) { throw; }
        catch (FileNotFoundException) { throw new ImportExecutionException("SOURCE_FILES_MISSING"); }
        catch (DirectoryNotFoundException) { throw new ImportExecutionException("SOURCE_FILES_MISSING"); }
        catch (HttpRequestException) { throw new ImportExecutionException("SOURCE_HTTP_ERROR"); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException
            or FormatException or ArgumentException or IOException or UnauthorizedAccessException
            or KeyNotFoundException or EndOfStreamException)
        {
            throw new ImportExecutionException("SOURCE_INVALID_RESPONSE");
        }
    }
}
