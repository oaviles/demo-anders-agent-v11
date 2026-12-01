using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.Core;

namespace ConfigureStudio;

public sealed class StudioEndpointConfigurator(HttpClient http, TokenCredential credential)
{
    private static readonly TokenRequestContext TokenContext = new(["https://ai.azure.com/.default"]);

    public async Task<Uri> EnableAsync(
        string? projectEndpoint, string agentName, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(projectEndpoint, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(endpoint.UserInfo) ||
            !string.IsNullOrEmpty(endpoint.Query) ||
            !string.IsNullOrEmpty(endpoint.Fragment) ||
            !Regex.IsMatch(endpoint.AbsolutePath, @"^/api/projects/[^/]+/?$"))
        {
            throw new ArgumentException(
                "FOUNDRY_PROJECT_ENDPOINT must be an HTTPS project URL ending in /api/projects/<project>.");
        }

        if (string.IsNullOrWhiteSpace(agentName) ||
            !Regex.IsMatch(agentName, @"\A[a-zA-Z0-9][a-zA-Z0-9_-]*\z"))
        {
            throw new ArgumentException("Supply an agent name containing only letters, numbers, hyphens, or underscores.");
        }

        var agentUri = new Uri(
            $"{endpoint.AbsoluteUri.TrimEnd('/')}/agents/{Uri.EscapeDataString(agentName)}?api-version=v1");

        // Merge-patch only these protocols; leave authorization, routing, and other protocols unchanged.
        using var patch = new HttpRequestMessage(HttpMethod.Patch, agentUri)
        {
            Content = new StringContent(
                """{"agent_endpoint":{"protocol_configuration":{"activity":{},"responses":{}}}}""",
                Encoding.UTF8, "application/merge-patch+json")
        };
        await AuthorizeAsync(patch, cancellationToken);
        using var patched = await http.SendAsync(patch, cancellationToken);
        patched.EnsureSuccessStatusCode();

        using var get = new HttpRequestMessage(HttpMethod.Get, agentUri);
        await AuthorizeAsync(get, cancellationToken);
        using var response = await http.SendAsync(get, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("agent_endpoint", out var agentEndpoint) ||
            agentEndpoint.ValueKind != JsonValueKind.Object ||
            !agentEndpoint.TryGetProperty("protocol_configuration", out var protocols) ||
            !HasProtocol(protocols, "activity") || !HasProtocol(protocols, "responses"))
        {
            throw new InvalidOperationException(
                "Foundry did not return enabled Activity and Responses protocols. Check the agent endpoint configuration.");
        }

        return agentUri;
    }

    private async Task AuthorizeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await credential.GetTokenAsync(TokenContext, cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
    }

    private static bool HasProtocol(JsonElement protocols, string name) =>
        protocols.ValueKind == JsonValueKind.Object &&
        protocols.TryGetProperty(name, out var protocol) && protocol.ValueKind == JsonValueKind.Object;
}
