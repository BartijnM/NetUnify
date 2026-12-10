using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetUnify.Api.Mapping;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

/// <summary>
/// Gevalideerde WGS84-leesbbox: west,zuid,oost,noord in lengtegraad/breedtegraad.
/// Alleen een leesfilter op opgeslagen assets; de importselectie verandert niet.
/// </summary>
public sealed record Wgs84Bbox(double West, double South, double East, double North)
{
    public const double MinLongitude = 3, MaxLongitude = 8, MinLatitude = 50, MaxLatitude = 54;
    public const double MaxSpanDegrees = 0.1;

    public static Wgs84Bbox? Parse(string? value)
    {
        if (value is null) return null;
        var parts = value.Split(',');
        if (value.Length > 200 || parts.Length != 4) throw Invalid();
        var numbers = new double[4];
        for (var i = 0; i < 4; i++)
            if (!double.TryParse(parts[i], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out numbers[i]) || !double.IsFinite(numbers[i]))
                throw Invalid();
        var box = new Wgs84Bbox(numbers[0], numbers[1], numbers[2], numbers[3]);
        // Kleine marge voor decimale representatie (0.1 is in binaire vorm niet exact).
        const double epsilon = 1e-9;
        if (box.West >= box.East || box.South >= box.North
            || box.West < MinLongitude || box.East > MaxLongitude
            || box.South < MinLatitude || box.North > MaxLatitude
            || box.East - box.West > MaxSpanDegrees + epsilon
            || box.North - box.South > MaxSpanDegrees + epsilon)
            throw Invalid();
        return box;
    }

    public string Canonical => string.Join(',', new[] { West, South, East, North }
        .Select(v => v.ToString("R", CultureInfo.InvariantCulture)));

    public double[] ToArray() => [West, South, East, North];

    public Polygon ToRdPolygon() => RdToWgs84Transformer.Wgs84BoxToRd(West, South, East, North);

    private static ApiException Invalid() => new(400, "INVALID_BBOX");
}

/// <summary>Gevalideerde leesfilters voor GET /assets en GET /insights.</summary>
public sealed record AssetFilters(string? Operator, string? VoltageClass, string? Material,
    Wgs84Bbox? Bbox, Guid? JobId)
{
    public static AssetFilters Parse(string? operatorFilter, string? voltageClass, string? material,
        string? bbox, string? jobId)
    {
        string? op = null;
        if (operatorFilter is not null)
            op = ImportSourceProfile.All.Select(p => p.Operator).Distinct().FirstOrDefault(
                     value => value.Equals(operatorFilter, StringComparison.OrdinalIgnoreCase))
                 ?? throw new ApiException(400, "INVALID_REQUEST");
        string? voltage = null;
        if (voltageClass is not null)
            voltage = ImportSourceProfile.All.Select(p => p.VoltageClass).Distinct().FirstOrDefault(
                          value => value.Equals(voltageClass, StringComparison.OrdinalIgnoreCase))
                      ?? throw new ApiException(400, "INVALID_REQUEST");
        if (material is not null && (material.Length > 128 || material.Any(char.IsControl)))
            throw new ApiException(400, "INVALID_REQUEST");
        Guid? job = null;
        if (jobId is not null)
        {
            if (!Guid.TryParseExact(jobId, "D", out var parsed)) throw new ApiException(400, "INVALID_REQUEST");
            job = parsed;
        }
        return new AssetFilters(op, voltage, material, Wgs84Bbox.Parse(bbox), job);
    }

    /// <summary>Stabiele tekst voor cursorbinding; volgorde en notatie liggen vast.</summary>
    public string CursorContext(int limit) => JsonSerializer.Serialize(new
    {
        limit, op = Operator, voltageClass = VoltageClass, material = Material,
        bbox = Bbox?.Canonical, jobId = JobId?.ToString("D")
    });

    public IEnumerable<KeyValuePair<string, string?>> QueryValues()
    {
        if (Operator is not null) yield return new("operator", Operator);
        if (VoltageClass is not null) yield return new("voltageClass", VoltageClass);
        if (Material is not null) yield return new("material", Material);
        if (Bbox is not null) yield return new("bbox", Bbox.Canonical);
        if (JobId is not null) yield return new("jobId", JobId.Value.ToString("D"));
    }

    public object Describe() => new
    {
        @operator = Operator, voltageClass = VoltageClass, material = Material,
        bbox = Bbox?.ToArray(), jobId = JobId
    };
}

public static class ApiRequestGuard
{
    /// <summary>Weigert onbekende, herhaalde of lege queryparameters met een veilige foutcode.</summary>
    public static void CheckQuery(HttpRequest request, params string[] allowed)
    {
        if (request.Query.TryGetValue("cursor", out var cursors)
            && cursors.Count == 1 && string.IsNullOrWhiteSpace(cursors[0]))
            throw new ApiException(400, "INVALID_CURSOR");
        if (request.Query.Any(q => !allowed.Contains(q.Key, StringComparer.Ordinal)
            || q.Value.Count != 1 || string.IsNullOrWhiteSpace(q.Value[0])))
            throw new ApiException(400, "INVALID_REQUEST");
    }
}
