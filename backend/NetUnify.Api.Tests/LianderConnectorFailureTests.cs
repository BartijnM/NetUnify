using System.Net;
using System.Text;
using NetUnify.Api.Connectors;

namespace NetUnify.Api.Tests;

public sealed class LianderConnectorFailureTests
{
    [Fact]
    public async Task HttpFailureIsNotTreatedAsAnEmptyImport()
    {
        using var client = Client("{}", HttpStatusCode.ServiceUnavailable);
        await Assert.ThrowsAsync<HttpRequestException>(
            () => new LianderConnector(client).GetFeaturesAsync());
    }

    [Fact]
    public async Task ArcGisErrorWithHttp200IsRejected()
    {
        using var client = Client("""{"error":{"code":500,"message":"source error"}}""");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new LianderConnector(client).GetFeaturesAsync());
        Assert.Contains("foutantwoord", exception.Message);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("42")]
    public async Task FeaturesMustBeAnArray(string features)
    {
        using var client = Client($$"""
            {"spatialReference":{"wkid":28992},"features":{{features}}}
            """);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new LianderConnector(client).GetFeaturesAsync());
        Assert.Contains("features-array", exception.Message);
    }

    [Fact]
    public async Task ValidEmptySelectionRemainsAValidResult()
    {
        using var client = Client("""
            {"spatialReference":{"wkid":28992},"features":[]}
            """);
        var features = await new LianderConnector(client).GetFeaturesAsync();
        Assert.Equal(0, features.GetArrayLength());
    }

    [Fact]
    public async Task CancellationIsPropagated()
    {
        using var client = Client("{}");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new LianderConnector(client).GetFeaturesAsync(cancellation.Token));
    }

    private static HttpClient Client(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(new FixedHandler(json, status));

    private sealed class FixedHandler(string json, HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
