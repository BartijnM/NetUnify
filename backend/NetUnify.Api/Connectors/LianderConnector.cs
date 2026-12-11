using System.Text.Json;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Connectors;

public sealed class LianderConnector(HttpClient httpClient)
{
    private const string LayerUrl =
        "https://services1.arcgis.com/v6W5HAVrpgSg3vts/arcgis/rest/services/" +
        "Liander_Open_Data_Elektra/FeatureServer/112";

    /// <summary>Vaste sample-selectie: één aanvraag, maximaal 100 records; een afgekapt antwoord wordt geweigerd.</summary>
    public async Task<JsonElement> GetFeaturesAsync(
        CancellationToken cancellationToken = default)
    {
        const string url = LayerUrl + "/query" +
            "?where=1%3D1" +
            "&geometry=210650%2C467800%2C210850%2C468000" +
            "&geometryType=esriGeometryEnvelope" +
            "&inSR=28992&outSR=28992" +
            "&spatialRel=esriSpatialRelIntersects" +
            "&outFields=*&returnGeometry=true" +
            "&orderByFields=OBJECTID%20ASC" +
            "&resultRecordCount=100&f=json";

        using var response = await httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(
            cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            stream, cancellationToken: cancellationToken);

        var root = document.RootElement;
        Validate(root, allowNextPage: false);
        return root.GetProperty("features").Clone();
    }

    /// <summary>Vrij gekozen gebied: telling, daarna pagina's; boven <paramref name="maxRecords"/> een weigering.</summary>
    public Task<JsonElement> GetAreaFeaturesAsync(RdArea area, int maxRecords, TimeSpan requestTimeout,
        TimeProvider clock, CancellationToken cancellationToken = default) =>
        ArcGisAreaQuery.GetFeaturesAsync(httpClient, LayerUrl, "*", area, maxRecords, requestTimeout, clock,
            root => Validate(root, allowNextPage: true), cancellationToken);

    private static void Validate(JsonElement root, bool allowNextPage)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(
                "Liander heeft een ongeldig antwoord teruggegeven.");
        }

        if (root.TryGetProperty("error", out _))
        {
            throw new InvalidOperationException(
                "Liander heeft een foutantwoord teruggegeven.");
        }

        if (allowNextPage)
        {
            ArcGisAreaQuery.RequireBooleanTransferFlag(root, "Liander");
        }
        else if (root.TryGetProperty("exceededTransferLimit", out var exceeded)
            && exceeded.GetBoolean())
        {
            throw new InvalidOperationException(
                "De Liander-selectie is afgekapt. Paginering is nodig.");
        }

        if (!root.TryGetProperty("spatialReference", out var spatialReference)
            || spatialReference.ValueKind != JsonValueKind.Object
            || !spatialReference.TryGetProperty("wkid", out var wkid)
            || wkid.ValueKind != JsonValueKind.Number
            || !wkid.TryGetInt32(out var wkidValue)
            || wkidValue != 28992)
        {
            throw new InvalidOperationException(
                "Het Liander-antwoord moet spatialReference.wkid 28992 bevatten.");
        }

        if (spatialReference.TryGetProperty("latestWkid", out var latestWkid)
            && (latestWkid.ValueKind != JsonValueKind.Number
                || !latestWkid.TryGetInt32(out var latestWkidValue)
                || latestWkidValue != 28992))
        {
            throw new InvalidOperationException(
                "Het Liander-antwoord bevat een ongeldige of afwijkende latestWkid.");
        }

        if (!root.TryGetProperty("features", out var features)
            || features.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "Het Liander-antwoord bevat geen geldige features-array.");
        }
    }
}
