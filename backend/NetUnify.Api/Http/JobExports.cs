using System.Globalization;
using System.Text;
using NetUnify.Api.Mapping;
using NetUnify.Api.Models;

namespace NetUnify.Api.Http;

public static class JobExports
{
    public static object GeoJson(ImportResult result) => new
    {
        type = "FeatureCollection",
        metadata = new { result.JobId, result.MappingVersion, crs = "EPSG:4326" },
        features = result.Assets.Select(asset => Feature(asset, result.MappingVersion)).ToArray()
    };

    /// <summary>
    /// Eén GeoJSON-feature met een afzonderlijke WGS84-kopie van de volledige RD-geometrie.
    /// De doorgegeven RD-geometrie wordt niet gewijzigd of afgeknipt.
    /// </summary>
    public static object Feature(Asset asset, string mappingVersion)
    {
        var projected = RdToWgs84Transformer.ToWgs84(asset.Geometry);
        return new
        {
            type = "Feature", id = asset.AssetId.ToString(),
            properties = new
            {
                asset.JobId, asset.SourceRecordId, asset.Operator, asset.SourceDataset,
                MappingVersion = mappingVersion, asset.Discipline, asset.AssetType, asset.VoltageClass,
                asset.VoltageKv, asset.Material
            },
            geometry = new
            {
                type = "MultiLineString",
                coordinates = Enumerable.Range(0, projected.NumGeometries)
                    .Select(i => projected.GetGeometryN(i).Coordinates
                        .Select(point => new[] { point.X, point.Y }).ToArray()).ToArray()
            }
        };
    }

    public static byte[] ErrorsCsv(Guid jobId, IReadOnlyList<QuarantineRecord> errors)
    {
        var csv = new StringBuilder("jobId,recordNumber,sourceRecordId,reasonCode\r\n");
        foreach (var error in errors)
        {
            csv.Append(Cell(jobId.ToString())).Append(',')
                .Append(Cell(error.RecordNumber.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Cell(error.SourceRecordId ?? "")).Append(',')
                .Append(Cell(error.ReasonCode)).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    public static string Cell(string value)
    {
        var probe = value.AsSpan().TrimStart();
        if (!probe.IsEmpty && (probe[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n'
            || char.IsControl(value[0]))) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
