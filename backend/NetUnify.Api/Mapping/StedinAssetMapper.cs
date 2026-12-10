using System.Globalization;
using NetTopologySuite.Features;
using NetUnify.Api.Models;

namespace NetUnify.Api.Mapping;

public static class StedinAssetMapper
{
    public const string MappingVersion = "stedin-mv-v1";

    public static string GetSourceRecordId(
        IFeature feature,
        int recordNumber)
    {
        ArgumentNullException.ThrowIfNull(feature);

        if (recordNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(recordNumber));
        }

        if (feature.Attributes is null
            || !feature.Attributes.Exists("Id")
            || feature.Attributes["Id"] is null)
        {
            throw new FormatException("SOURCE_ID_MISSING");
        }

        if (feature.Attributes["Id"] is not string originalId)
        {
            throw new FormatException("SOURCE_ID_INVALID");
        }

        originalId = originalId.Trim();

        if (originalId.Length == 0)
        {
            throw new FormatException("SOURCE_ID_MISSING");
        }

        return recordNumber.ToString(CultureInfo.InvariantCulture)
            + ":"
            + Uri.EscapeDataString(originalId);
    }

    public static Asset Map(
        IFeature feature,
        int recordNumber,
        string snapshotId,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        if (snapshotId is null
            || snapshotId.Length != 64
            || snapshotId.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ArgumentException(
                "De snapshot-ID moet uit 64 hexadecimale tekens bestaan.",
                nameof(snapshotId));
        }

        var sourceRecordId = GetSourceRecordId(
            feature, recordNumber);

        var geometry = StedinGeometryMapper.Map(feature.Geometry, cancellationToken);

        return new Asset(
            AssetId: Guid.NewGuid(),
            Operator: "Stedin",
            SourceDataset:
                "Stedin/Middenspanningsverbindingen/"
                + snapshotId.ToLowerInvariant(),
            SourceRecordId: sourceRecordId,
            Discipline: "electricity",
            AssetType: "cable",
            VoltageClass: "MV",
            VoltageKv: null,
            Material: null,
            Geometry: geometry,
            JobId: jobId);
    }
}
