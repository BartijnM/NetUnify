using System.Globalization;
using System.Text.Json;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Connectors;

/// <summary>Het gekozen gebied bevat meer records dan een import mag publiceren.</summary>
public sealed class SourceSelectionTooLargeException(long count, int limit)
    : Exception($"De selectie bevat {count} records; de grens is {limit}.")
{
    public long Count { get; } = count;
    public int Limit { get; } = limit;
}

/// <summary>
/// Gepagineerde ArcGIS-query voor een vrij gekozen RD-gebied. Eerst een telling: boven de grens volgt een
/// weigering vóór er features worden opgehaald. Daarna pagina's op OBJECTID-volgorde met resultOffset.
/// Iedere aanvraag heeft een eigen time-out. Een pagina valideert dezelfde CRS- en foutregels als de vaste
/// query; exceededTransferLimit betekent hier alleen dat er een volgende pagina is.
/// </summary>
internal static class ArcGisAreaQuery
{
    public const int PageSize = 1000;

    public static async Task<JsonElement> GetFeaturesAsync(HttpClient httpClient, string layerUrl, string outFields,
        RdArea area, int maxRecords, TimeSpan requestTimeout, TimeProvider clock,
        Action<JsonElement> validatePage, CancellationToken cancellationToken)
    {
        var filter = "?where=1%3D1&geometry=" + Uri.EscapeDataString(area.QueryEnvelope)
            + "&geometryType=esriGeometryEnvelope&inSR=28992&spatialRel=esriSpatialRelIntersects";

        var countRoot = await GetJsonAsync(httpClient, layerUrl + "/query" + filter + "&returnCountOnly=true&f=json",
            requestTimeout, clock, cancellationToken);
        if (countRoot.ValueKind != JsonValueKind.Object || countRoot.TryGetProperty("error", out _)
            || !countRoot.TryGetProperty("count", out var countElement)
            || countElement.ValueKind != JsonValueKind.Number || !countElement.TryGetInt64(out var count) || count < 0)
            throw new InvalidOperationException("De bron gaf geen geldige telling terug.");
        if (count > maxRecords) throw new SourceSelectionTooLargeException(count, maxRecords);

        var features = new List<JsonElement>();
        var offset = 0;
        while (true)
        {
            var url = layerUrl + "/query" + filter + "&outSR=28992&outFields=" + outFields
                + "&returnGeometry=true&orderByFields=OBJECTID%20ASC"
                + "&resultOffset=" + offset.ToString(CultureInfo.InvariantCulture)
                + "&resultRecordCount=" + PageSize.ToString(CultureInfo.InvariantCulture) + "&f=json";
            var root = await GetJsonAsync(httpClient, url, requestTimeout, clock, cancellationToken);
            validatePage(root);
            var page = root.GetProperty("features");
            var more = root.TryGetProperty("exceededTransferLimit", out var exceeded) && exceeded.GetBoolean();
            foreach (var feature in page.EnumerateArray()) features.Add(feature.Clone());
            if (features.Count > maxRecords) throw new SourceSelectionTooLargeException(features.Count, maxRecords);
            var received = page.GetArrayLength();
            if (received == 0 || (!more && received < PageSize)) break;
            offset += received;
        }
        return JsonSerializer.SerializeToElement(features);
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient httpClient, string url, TimeSpan timeout,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        using var timer = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        using var response = await httpClient.GetAsync(url, linked.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: linked.Token);
        return document.RootElement.Clone();
    }

    /// <summary>exceededTransferLimit is optioneel, maar moet een boolean zijn als het voorkomt.</summary>
    public static void RequireBooleanTransferFlag(JsonElement root, string source)
    {
        if (root.TryGetProperty("exceededTransferLimit", out var exceeded)
            && exceeded.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidOperationException($"{source} heeft een ongeldige transferlimietmelding teruggegeven.");
    }
}
