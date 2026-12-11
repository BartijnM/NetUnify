using System.Net;
using System.Text;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.Esri;

namespace NetUnify.E2EHost;

/// <summary>
/// Vaste bronantwoorden voor de browsertests. Dit zijn verzonnen testlijnen binnen de vaste selecties,
/// geen echte brondata en geen live broncontrole. Er gaat nooit een verzoek naar het netwerk: een
/// onverwachte host geeft een exceptie.
///
/// Draaiboek per bron (de browsertests volgen deze volgorde):
/// - Liander: 1e aanroep 6 records (5 geldig, 1 zonder OBJECTID → quarantaine); 2e aanroep blijft hangen
///   tot de job wordt geannuleerd; daarna weer de 6 records.
/// - Enexis: 1e aanroep HTTP 503 (bronfout → mislukte job); daarna 4 geldige records.
/// - Stedin: een tijdelijke shapefile met 4 records, waarvan de eerste 3 actief gelezen worden.
/// - Gebiedsimport (B06): een telvraag (returnCountOnly) en paginavragen (resultOffset) krijgen een eigen
///   vast antwoord en tellen niet mee in het draaiboek hierboven. De telling is het aantal testlijnen;
///   pagina 1 geeft ze allemaal, een volgende pagina is leeg. Er wordt niet op het gebied gefilterd.
/// </summary>
public static class FixtureSources
{
    private static int _lianderCalls;
    private static int _enexisCalls;

    public static HttpMessageHandler Liander() => new Handler("services1.arcgis.com", async (call, token) =>
    {
        if (call == 2)
        {
            Console.WriteLine("E2E-bron Liander: aanroep 2 wacht tot annulering.");
            await Task.Delay(Timeout.Infinite, token);
        }
        return Json(LianderResponse);
    }, () => Interlocked.Increment(ref _lianderCalls), LianderFeatures);

    public static HttpMessageHandler Enexis() => new Handler("geoservices.provinciegroningen.nl", (call, _) =>
        Task.FromResult(call == 1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("tijdelijk niet beschikbaar") }
            : Json(EnexisResponse)),
        () => Interlocked.Increment(ref _enexisCalls), EnexisFeatures);

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler(string host, Func<int, CancellationToken, Task<HttpResponseMessage>> respond,
        Func<int> next, string[] areaFeatures) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || uri.Host != host)
                throw new InvalidOperationException("E2E-bron: onverwachte bestemming; er wordt niets via het netwerk opgehaald.");
            if (uri.Query.Contains("returnCountOnly=true", StringComparison.Ordinal))
            {
                Console.WriteLine($"E2E-bron {host}: gebiedstelling (vast antwoord, geen netwerk).");
                return Json($$"""{"count":{{areaFeatures.Length}}}""");
            }
            if (uri.Query.Contains("resultOffset=", StringComparison.Ordinal))
            {
                var first = uri.Query.Contains("resultOffset=0&", StringComparison.Ordinal);
                Console.WriteLine($"E2E-bron {host}: gebiedspagina (vast antwoord, geen netwerk).");
                return Json(Response(first ? areaFeatures : Array.Empty<string>()));
            }
            var call = next();
            Console.WriteLine($"E2E-bron {host}: aanroep {call} (vast antwoord, geen netwerk).");
            return await respond(call, token);
        }
    }

    private static string Feature(string attributes, params (int X, int Y)[] points) =>
        "{\"attributes\":" + attributes + ",\"geometry\":{\"paths\":[["
        + string.Join(",", points.Select(p => $"[{p.X},{p.Y}]")) + "]]}}";

    private static string Response(params string[] features) =>
        "{\"spatialReference\":{\"wkid\":28992,\"latestWkid\":28992},\"geometryType\":\"esriGeometryPolyline\","
        + "\"features\":[" + string.Join(",", features) + "]}";

    // Liander-LS: vaste RD-bbox [210650, 467800, 210850, 468000].
    private static readonly string[] LianderFeatures =
    [
        Feature("""{"OBJECTID":91001}""", (210660, 467820), (210700, 467860), (210740, 467870)),
        Feature("""{"OBJECTID":91002}""", (210700, 467900), (210760, 467905)),
        Feature("""{"OBJECTID":91003}""", (210760, 467905), (210820, 467960)),
        Feature("""{"OBJECTID":91004}""", (210680, 467950), (210690, 467990)),
        Feature("""{"OBJECTID":91005}""", (210800, 467810), (210840, 467850)),
        Feature("""{"naam":"zonder bron-ID"}""", (210710, 467810), (210720, 467830)),
    ];

    private static readonly string LianderResponse = Response(LianderFeatures);

    // Enexis-MS: vaste RD-bbox [252500, 608250, 252700, 608450]; één record zonder spanningseenheid.
    private static readonly string[] EnexisFeatures =
    [
        Feature("""{"OBJECTID":72001,"nominalvoltage":10000,"nominalvoltageuom":"V"}""", (252510, 608260), (252560, 608300)),
        Feature("""{"OBJECTID":72002,"nominalvoltage":20,"nominalvoltageuom":"kV"}""", (252560, 608300), (252640, 608330)),
        Feature("""{"OBJECTID":72003,"nominalvoltage":10000,"nominalvoltageuom":"V"}""", (252600, 608380), (252690, 608440)),
        Feature("""{"OBJECTID":72004,"nominalvoltage":10000,"nominalvoltageuom":null}""", (252520, 608400), (252580, 608420)),
    ];

    private static readonly string EnexisResponse = Response(EnexisFeatures);

    /// <summary>Schrijft een kleine Stedin-shapefile (RD New, UTF-8) met vier testlijnen bij Utrecht.</summary>
    public static string WriteStedinShapefile(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = System.IO.Path.Combine(directory, "Middenspanningsverbindingen.shp");
        var factory = new GeometryFactory(new PrecisionModel(), 28992);
        var features = Enumerable.Range(0, 4).Select(index => new Feature(
            factory.CreateMultiLineString([factory.CreateLineString(
            [
                new Coordinate(136000 + index * 60, 455000), new Coordinate(136040 + index * 60, 455090)
            ])]), new AttributesTable { { "Id", $"MS-TEST-{index + 1}" } })).ToArray();
        const string rd = """
            PROJCS["RD_New",GEOGCS["GCS_Amersfoort",DATUM["D_Amersfoort",
            SPHEROID["Bessel_1841",6377397.155,299.1528128]],PRIMEM["Greenwich",0.0],
            UNIT["Degree",0.0174532925199433]],PROJECTION["Double_Stereographic"],
            PARAMETER["False_Easting",155000.0],PARAMETER["False_Northing",463000.0],
            PARAMETER["Central_Meridian",5.38763888888889],PARAMETER["Scale_Factor",0.9999079],
            PARAMETER["Latitude_Of_Origin",52.15616055555555],UNIT["Meter",1.0]]
            """;
        Shapefile.WriteAllFeatures(features, path, projection: rd, encoding: Encoding.UTF8);
        File.WriteAllText(System.IO.Path.ChangeExtension(path, ".cpg"), "UTF-8");
        return path;
    }
}
