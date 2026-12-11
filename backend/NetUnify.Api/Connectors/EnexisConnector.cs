using System.Text.Json;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Connectors;

public sealed class EnexisConnector(HttpClient httpClient)
{
    private const string LayerUrl =
        "https://geoservices.provinciegroningen.nl/server/rest/services/" +
        "BasisdataExtern/EnergieEnexis/MapServer/2";

    private const string OutFields = "OBJECTID%2Cnominalvoltage%2Cnominalvoltageuom";

    /// <summary>Vaste sample-selectie: één aanvraag, maximaal 100 records; een afgekapt antwoord wordt geweigerd.</summary>
    public async Task<JsonElement> GetResponseAsync(
        CancellationToken cancellationToken = default)
    {
        const string url = LayerUrl + "/query" +
            "?where=1%3D1" +
            "&geometry=252500%2C608250%2C252700%2C608450" +
            "&geometryType=esriGeometryEnvelope" +
            "&inSR=28992&outSR=28992" +
            "&spatialRel=esriSpatialRelIntersects" +
            "&outFields=" + OutFields +
            "&returnGeometry=true" +
            "&orderByFields=OBJECTID%20ASC" +
            "&resultRecordCount=100&f=json";

        using var response = await httpClient.GetAsync(
            url, cancellationToken);

        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(
            cancellationToken);

        using var document = await JsonDocument.ParseAsync(
            stream, cancellationToken: cancellationToken);

        var root = document.RootElement;
        Validate(root, allowNextPage: false);
        return root.Clone();
    }

    /// <summary>Vrij gekozen gebied: telling, daarna pagina's; boven <paramref name="maxRecords"/> een weigering.</summary>
    public Task<JsonElement> GetAreaFeaturesAsync(RdArea area, int maxRecords, TimeSpan requestTimeout,
        TimeProvider clock, CancellationToken cancellationToken = default) =>
        ArcGisAreaQuery.GetFeaturesAsync(httpClient, LayerUrl, OutFields, area, maxRecords, requestTimeout, clock,
            root => Validate(root, allowNextPage: true), cancellationToken);

    private static void Validate(JsonElement root, bool allowNextPage)
    {
        if (root.ValueKind != JsonValueKind.Object
            || root.TryGetProperty("error", out _))
        {
            throw new InvalidOperationException(
                "Enexis heeft een ongeldig antwoord of bronfout teruggegeven.");
        }

        ArcGisAreaQuery.RequireBooleanTransferFlag(root, "Enexis");
        if (!allowNextPage
            && root.TryGetProperty("exceededTransferLimit", out var exceeded)
            && exceeded.GetBoolean())
        {
            throw new InvalidOperationException(
                "De Enexis-selectie is afgekapt. Paginering is nodig.");
        }

        if (!root.TryGetProperty("spatialReference", out var spatialReference)
            || spatialReference.ValueKind != JsonValueKind.Object
            || !spatialReference.TryGetProperty("wkid", out var wkid)
            || wkid.ValueKind != JsonValueKind.Number
            || !wkid.TryGetInt32(out var wkidValue)
            || wkidValue != 28992)
        {
            throw new InvalidOperationException(
                "Het Enexis-antwoord moet spatialReference.wkid 28992 bevatten.");
        }

        if (spatialReference.TryGetProperty("latestWkid", out var latestWkid)
            && (latestWkid.ValueKind != JsonValueKind.Number
                || !latestWkid.TryGetInt32(out var latestWkidValue)
                || latestWkidValue != 28992))
        {
            throw new InvalidOperationException(
                "Het Enexis-antwoord bevat een ongeldige of afwijkende latestWkid.");
        }

        if (!root.TryGetProperty("geometryType", out var geometryType)
            || geometryType.ValueKind != JsonValueKind.String
            || geometryType.GetString() != "esriGeometryPolyline")
        {
            throw new InvalidOperationException(
                "Het Enexis-antwoord moet lijngeometrie bevatten.");
        }

        if (!root.TryGetProperty("features", out var features)
            || features.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "Het Enexis-antwoord bevat geen geldige features-array.");
        }
    }
}
