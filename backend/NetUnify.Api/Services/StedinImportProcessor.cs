using NetTopologySuite.Features;
using NetUnify.Api.Mapping;
using NetUnify.Api.Models;

namespace NetUnify.Api.Services;

public static class StedinImportProcessor
{
    public static ImportResult Process(
        IReadOnlyList<(int RecordNumber, IFeature Feature)> records,
        string snapshotId,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        if (snapshotId is null
            || snapshotId.Length != 64
            || snapshotId.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ArgumentException(
                "De snapshot-ID moet uit 64 hexadecimale tekens bestaan.",
                nameof(snapshotId));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var assets = new List<Asset>();
        var quarantine = new List<QuarantineRecord>();

        var candidates = new List<(
            int RecordNumber,
            string SourceRecordId,
            IFeature Feature)>();

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var sourceId = StedinAssetMapper.GetSourceRecordId(
                    record.Feature, record.RecordNumber);

                candidates.Add((
                    record.RecordNumber,
                    sourceId,
                    record.Feature));
            }
            catch (FormatException exception)
            {
                quarantine.Add(new QuarantineRecord(
                    jobId,
                    record.RecordNumber,
                    null,
                    exception.Message));
            }
        }

        var duplicateIds = candidates
            .GroupBy(candidate => candidate.SourceRecordId)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (duplicateIds.Contains(candidate.SourceRecordId))
            {
                quarantine.Add(new QuarantineRecord(
                    jobId,
                    candidate.RecordNumber,
                    candidate.SourceRecordId,
                    "SOURCE_ID_DUPLICATE"));

                continue;
            }

            try
            {
                var asset = StedinAssetMapper.Map(
                    candidate.Feature,
                    candidate.RecordNumber,
                    snapshotId,
                    jobId, cancellationToken);

                assets.Add(asset);
            }
            catch (FormatException exception)
            {
                quarantine.Add(new QuarantineRecord(
                    jobId,
                    candidate.RecordNumber,
                    candidate.SourceRecordId,
                    exception.Message));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new ImportResult(
            jobId,
            MappingVersion: StedinAssetMapper.MappingVersion,
            Read: records.Count,
            Assets: assets.ToArray(),
            Quarantine: quarantine
                .OrderBy(record => record.RecordNumber)
                .ToArray());
    }
}
