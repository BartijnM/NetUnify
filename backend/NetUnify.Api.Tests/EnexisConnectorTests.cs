using System.Net;
using System.Text;
using NetUnify.Api.Connectors;

namespace NetUnify.Api.Tests;

public sealed class EnexisConnectorTests
{
    [Theory]
    [InlineData("""{"wkid":28992}""")]
    [InlineData("""{"wkid":28992,"latestWkid":28992}""")]
    public async Task ValidRdResponseRemainsReadable(string crs)
    {
        using var client = Client(Response(crs: crs));

        var response = await new EnexisConnector(client)
            .GetResponseAsync();

        Assert.Equal(
            28992,
            response.GetProperty("spatialReference")
                .GetProperty("wkid").GetInt32());

        var features = response.GetProperty("features");

        Assert.Equal(1, features.GetArrayLength());
        Assert.Equal(
            123,
            features[0].GetProperty("attributes")
                .GetProperty("OBJECTID").GetInt32());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"error":{"code":500}}""")]
    public async Task InvalidResponseIsRejected(string json)
    {
        using var client = Client(json);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new EnexisConnector(client).GetResponseAsync());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"wkid":null}""")]
    [InlineData("""{"wkid":"28992"}""")]
    [InlineData("""{"wkid":4326}""")]
    [InlineData("""{"wkid":2147483648}""")]
    [InlineData("""{"wkid":28992,"latestWkid":4326}""")]
    [InlineData("""{"wkid":28992,"latestWkid":null}""")]
    [InlineData("""{"wkid":28992,"latestWkid":"28992"}""")]
    [InlineData("""{"wkid":28992,"latestWkid":2147483648}""")]
    public async Task InvalidCrsMetadataIsRejected(string crs)
    {
        using var client = Client(Response(crs: crs));

        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new EnexisConnector(client).GetResponseAsync());

        Assert.Contains("Enexis-antwoord", exception.Message);
    }

    [Theory]
    [InlineData("\"esriGeometryPoint\"")]
    [InlineData("null")]
    [InlineData("42")]
    public async Task InvalidGeometryTypeIsRejected(string geometryType)
    {
        using var client = Client(
            Response(geometryType: geometryType));

        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new EnexisConnector(client).GetResponseAsync());

        Assert.Contains("lijngeometrie", exception.Message);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("42")]
    public async Task FeaturesMustBeAnArray(string features)
    {
        using var client = Client(Response(features: features));

        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new EnexisConnector(client).GetResponseAsync());

        Assert.Contains("features-array", exception.Message);
    }

    [Fact]
    public async Task TruncatedResponseIsRejected()
    {
        using var client = Client(Response(transferFlag: "true"));

        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new EnexisConnector(client).GetResponseAsync());

        Assert.Contains("afgekapt", exception.Message);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"true\"")]
    [InlineData("42")]
    public async Task InvalidTransferFlagIsRejected(string transferFlag)
    {
        using var client = Client(
            Response(transferFlag: transferFlag));

        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new EnexisConnector(client).GetResponseAsync());

        Assert.Contains("transferlimiet", exception.Message);
    }

    [Fact]
    public async Task MissingTransferFlagIsAllowed()
    {
        var json = Response().Replace(
            "\"exceededTransferLimit\": false,", "");

        using var client = Client(json);

        var response = await new EnexisConnector(client)
            .GetResponseAsync();

        Assert.Equal(
            1,
            response.GetProperty("features").GetArrayLength());
    }

    [Fact]
    public async Task ValidEmptySelectionIsAllowed()
    {
        using var client = Client(Response(features: "[]"));

        var response = await new EnexisConnector(client)
            .GetResponseAsync();

        Assert.Equal(
            0,
            response.GetProperty("features").GetArrayLength());
    }

    [Fact]
    public async Task HttpFailureIsPropagated()
    {
        using var client = Client(
            "{}",
            HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => new EnexisConnector(client).GetResponseAsync());
    }

    [Fact]
    public async Task CancellationIsPropagated()
    {
        using var client = Client(Response());
        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new EnexisConnector(client)
                .GetResponseAsync(cancellation.Token));
    }

    [Fact]
    public async Task QueryUsesTheAgreedSelection()
    {
        var handler = new FixedResponseHandler(Response());
        using var client = new HttpClient(handler);

        await new EnexisConnector(client).GetResponseAsync();

        Assert.NotNull(handler.RequestedUri);

        var query = Uri.UnescapeDataString(
            handler.RequestedUri!.Query);

        Assert.Contains(
            "geometry=252500,608250,252700,608450", query);
        Assert.Contains("inSR=28992", query);
        Assert.Contains("outSR=28992", query);
        Assert.Contains(
            "spatialRel=esriSpatialRelIntersects", query);
        Assert.Contains("returnGeometry=true", query);
        Assert.Contains("orderByFields=OBJECTID ASC", query);
        Assert.Contains("resultRecordCount=100", query);
        Assert.Contains(
            "outFields=OBJECTID,nominalvoltage,nominalvoltageuom",
            query);
    }

    private static string Response(
        string crs =
            """{"wkid":28992,"latestWkid":28992}""",
        string geometryType = "\"esriGeometryPolyline\"",
        string features =
            """[{"attributes":{"OBJECTID":123}}]""",
        string transferFlag = "false")
    {
        const string template = """
        {
            "spatialReference": __CRS__,
            "geometryType": __TYPE__,
            "exceededTransferLimit": __TRANSFER__,
            "features": __FEATURES__
        }
        """;

        return template
            .Replace("__CRS__", crs)
            .Replace("__TYPE__", geometryType)
            .Replace("__TRANSFER__", transferFlag)
            .Replace("__FEATURES__", features);
    }

    private static HttpClient Client(
        string json,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpClient(new FixedResponseHandler(json, status));
    }

    private sealed class FixedResponseHandler(
        string json,
        HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public Uri? RequestedUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            RequestedUri = request.RequestUri;

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(
                    json,
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }
}