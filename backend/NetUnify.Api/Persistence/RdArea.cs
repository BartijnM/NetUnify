using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Geometries;

namespace NetUnify.Api.Persistence;

/// <summary>
/// Een vrij gekozen importgebied in RD New (EPSG:28992), in hele meters. Grenzen: binnen het RD-domein,
/// zijden van minstens 10 m en een oppervlak van hoogstens 25 km². De selectie-JSON heeft dezelfde vorm
/// als de vaste bbox-selecties, zodat dichtheid, idempotentie en weergave ongewijzigd werken.
/// </summary>
public sealed record RdArea(long MinX, long MinY, long MaxX, long MaxY)
{
    public const double MaxAreaKm2 = 25;
    public const int MaxRecords = 5000;
    public const long MinSideMeters = 10;
    private const long DomainMinX = -7000, DomainMaxX = 300000, DomainMinY = 289000, DomainMaxY = 629000;

    public double AreaKm2 => (MaxX - MinX) * (double)(MaxY - MinY) / 1_000_000d;

    /// <summary>Kleinste RD-gebied in hele meters dat de opgegeven envelop volledig bevat.</summary>
    public static RdArea Covering(Envelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (envelope.IsNull || !double.IsFinite(envelope.MinX) || !double.IsFinite(envelope.MaxX)
            || !double.IsFinite(envelope.MinY) || !double.IsFinite(envelope.MaxY))
            throw Error("INVALID_BBOX", "The area is not a finite envelope.");
        return Create((long)Math.Floor(envelope.MinX), (long)Math.Floor(envelope.MinY),
            (long)Math.Ceiling(envelope.MaxX), (long)Math.Ceiling(envelope.MaxY));
    }

    public static RdArea Create(long minX, long minY, long maxX, long maxY)
    {
        if (minX < DomainMinX || maxX > DomainMaxX || minY < DomainMinY || maxY > DomainMaxY
            || maxX - minX < MinSideMeters || maxY - minY < MinSideMeters)
            throw Error("INVALID_BBOX", "The area lies outside the RD domain or is too small.");
        var area = new RdArea(minX, minY, maxX, maxY);
        if (area.AreaKm2 > MaxAreaKm2) throw Error("AREA_TOO_LARGE", "The area exceeds 25 km².");
        return area;
    }

    /// <summary>Leest en valideert een opgeslagen gebiedsselectie; null als het geen geldige gebiedsselectie is.</summary>
    public static RdArea? FromSelectionJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("kind", out var kind) || kind.GetString() != "bbox"
                || !root.TryGetProperty("crs", out var crs) || crs.GetString() != "EPSG:28992"
                || !root.TryGetProperty("bbox", out var box) || box.ValueKind != JsonValueKind.Array
                || box.GetArrayLength() != 4)
                return null;
            var v = box.EnumerateArray().Select(e => e.GetInt64()).ToArray();
            var area = Create(v[0], v[1], v[2], v[3]);
            return area.ToSelectionJson() == json ? area : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException
            or JobStorageException)
        {
            return null;
        }
    }

    public string ToSelectionJson() => string.Create(CultureInfo.InvariantCulture,
        $$"""{"kind":"bbox","crs":"EPSG:28992","bbox":[{{MinX}},{{MinY}},{{MaxX}},{{MaxY}}]}""");

    /// <summary>Envelop voor ArcGIS-queries: minX,minY,maxX,maxY.</summary>
    public string QueryEnvelope => string.Create(CultureInfo.InvariantCulture, $"{MinX},{MinY},{MaxX},{MaxY}");

    public Polygon ToPolygon(GeometryFactory factory) => (Polygon)factory.ToGeometry(new Envelope(MinX, MaxX, MinY, MaxY));

    private static JobStorageException Error(string code, string message) => new(code, message);
}
