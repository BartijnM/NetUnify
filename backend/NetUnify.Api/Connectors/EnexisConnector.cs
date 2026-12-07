using System.Text.Json;

namespace NetUnify.Api.Connectors;

public sealed class EnexisConnector(HttpClient httpClient)
{
    public async Task<JsonElement> GetResponseAsync(
        CancellationToken cancellationToken = default)
    {
        const string url =
            "https://geoservices.provinciegroningen.nl/server/rest/services/" +
            "BasisdataExtern/EnergieEnexis/MapServer/2/query" +
            "?where=1%3D1" +
            "&geometry=252500%2C608250%2C252700%2C608450" +
            "&geometryType=esriGeometryEnvelope" +
            "&inSR=28992&outSR=28992" +
            "&spatialRel=esriSpatialRelIntersects" +
            "&outFields=OBJECTID%2Cnominalvoltage%2Cnominalvoltageuom" +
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

        if (root.ValueKind != JsonValueKind.Object
            || root.TryGetProperty("error", out _))
        {
            throw new InvalidOperationException(
                "Enexis heeft een ongeldig antwoord of bronfout teruggegeven.");
        }

        if (root.TryGetProperty("exceededTransferLimit", out var exceeded))
        {
            if (exceeded.ValueKind != JsonValueKind.True
                && exceeded.ValueKind != JsonValueKind.False)
            {
                throw new InvalidOperationException(
                    "Enexis heeft een ongeldige transferlimietmelding teruggegeven.");
            }

            if (exceeded.GetBoolean())
            {
                throw new InvalidOperationException(
                    "De Enexis-selectie is afgekapt. Paginering is nodig.");
            }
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

        return root.Clone();
    }
}