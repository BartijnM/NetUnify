using System.Globalization;
using System.Text.Json;
using NetUnify.Api.Models;

namespace NetUnify.Api.Mapping;

public static class EnexisAssetMapper
{
    public const string MappingVersion = "enexis-mv-v1";

    public static string GetSourceRecordId(JsonElement feature)
    {
        if (feature.ValueKind != JsonValueKind.Object
            || !feature.TryGetProperty("attributes", out var attributes)
            || attributes.ValueKind != JsonValueKind.Object
            || !attributes.TryGetProperty("OBJECTID", out var sourceId)
            || sourceId.ValueKind == JsonValueKind.Null)
        {
            throw new FormatException("SOURCE_ID_MISSING");
        }

        if (sourceId.ValueKind != JsonValueKind.Number
            || !sourceId.TryGetInt64(out var objectId))
        {
            throw new FormatException("SOURCE_ID_INVALID");
        }

        return objectId.ToString(CultureInfo.InvariantCulture);
    }

    public static Asset Map(JsonElement feature, Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var sourceRecordId = GetSourceRecordId(feature);
        var attributes = feature.GetProperty("attributes");

        feature.TryGetProperty("geometry", out var sourceGeometry);
        var geometry = ArcGisGeometryMapper.Map(sourceGeometry, cancellationToken);

        return new Asset(
            AssetId: Guid.NewGuid(),
            Operator: "Enexis",
            SourceDataset: "ProvincieGroningen/EnergieEnexis/2",
            SourceRecordId: sourceRecordId,
            Discipline: "electricity",
            AssetType: "cable",
            VoltageClass: "MV",
            VoltageKv: ReadVoltageKv(attributes),
            Material: null,
            Geometry: geometry,
            JobId: jobId);
    }

    private static double? ReadVoltageKv(JsonElement attributes)
    {
        if (!attributes.TryGetProperty("nominalvoltage", out var voltage)
            || voltage.ValueKind != JsonValueKind.Number
            || !voltage.TryGetDouble(out var value)
            || !double.IsFinite(value)
            || value <= 0
            || !attributes.TryGetProperty("nominalvoltageuom", out var unit)
            || unit.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return unit.GetString()?.Trim().ToUpperInvariant() switch
        {
            "V" => value / 1000d,
            "KV" => value,
            _ => null
        };
    }
}
