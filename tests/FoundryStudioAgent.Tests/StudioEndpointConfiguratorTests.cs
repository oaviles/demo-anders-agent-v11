using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core;
using ConfigureStudio;
using Xunit;

namespace FoundryStudioAgent.Tests;

public class StudioEndpointConfiguratorTests
{
    private const string Endpoint = "https://example.services.ai.azure.com/api/projects/demo";
    private const string Enabled = """{"agent_endpoint":{"protocol_configuration":{"activity":{},"responses":{}}}}""";

    [Fact]
    public async Task EnablesActivityWithMergePatchAndVerifiesReadback()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler(async request =>
        {
            Assert.Equal($"{Endpoint}/agents/studio-assistant?api-version=v1", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-token", request.Headers.Authorization?.Parameter);
            if (calls++ == 0)
            {
                Assert.Equal(HttpMethod.Patch, request.Method);
                Assert.Equal("application/merge-patch+json", request.Content!.Headers.ContentType!.MediaType);
                using var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync());
                var endpoint = body.RootElement.GetProperty("agent_endpoint");
                Assert.Single(endpoint.EnumerateObject());
                var protocols = endpoint.GetProperty("protocol_configuration");
                Assert.Equal(JsonValueKind.Object, protocols.GetProperty("activity").ValueKind);
                Assert.Equal(JsonValueKind.Object, protocols.GetProperty("responses").ValueKind);
                Assert.Equal(2, protocols.EnumerateObject().Count());
                return Json(HttpStatusCode.OK, "{}");
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            return Json(HttpStatusCode.OK, Enabled);
        }));

        await new StudioEndpointConfigurator(http, new Credential()).EnableAsync(Endpoint + "/", "studio-assistant");
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("""{"agent_endpoint":{"protocol_configuration":{"responses":{}}}}""")]
    [InlineData("""{"agent_endpoint":{"protocol_configuration":{"activity":null,"responses":{}}}}""")]
    [InlineData("""{"agent_endpoint":{"protocol_configuration":{"activity":{}}}}""")]
    [InlineData("""{"agent_endpoint":null}""")]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task IncompleteProtocolReadbackIsNotReportedAsSuccess(string readback)
    {
        using var http = new HttpClient(new Handler(request =>
            Task.FromResult(Json(HttpStatusCode.OK, request.Method == HttpMethod.Patch ? "{}" : readback))));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new StudioEndpointConfigurator(http, new Credential()).EnableAsync(Endpoint, "studio-assistant"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task FailedPatchStopsWithoutReadback(HttpStatusCode status)
    {
        var calls = 0;
        using var http = new HttpClient(new Handler(_ =>
        {
            calls++;
            return Task.FromResult(Json(status, "{}"));
        }));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new StudioEndpointConfigurator(http, new Credential()).EnableAsync(Endpoint, "studio-assistant"));
        Assert.Equal(status, exception.StatusCode);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task FailedReadbackIsNotReportedAsSuccess()
    {
        using var http = new HttpClient(new Handler(request => Task.FromResult(Json(
            request.Method == HttpMethod.Patch ? HttpStatusCode.OK : HttpStatusCode.Forbidden, "{}"))));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new StudioEndpointConfigurator(http, new Credential()).EnableAsync(Endpoint, "studio-assistant"));
        Assert.Equal(HttpStatusCode.Forbidden, exception.StatusCode);
    }

    [Theory]
    [InlineData("http://example.test/api/projects/demo", "agent")]
    [InlineData("https://example.test", "agent")]
    [InlineData(Endpoint + "?key=value", "agent")]
    [InlineData(Endpoint, "../other")]
    public async Task InvalidTargetIsRejectedBeforeSendingCredentials(string endpoint, string name)
    {
        using var http = new HttpClient(new Handler(_ => throw new Xunit.Sdk.XunitException("Unexpected HTTP request.")));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new StudioEndpointConfigurator(http, new Credential()).EnableAsync(endpoint, name));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }

    private sealed class Credential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            Assert.Equal(["https://ai.azure.com/.default"], requestContext.Scopes);
            return new AccessToken("test-token", DateTimeOffset.UtcNow.AddMinutes(5));
        }

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }
}
