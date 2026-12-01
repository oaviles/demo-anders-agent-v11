namespace StudioAgent;

public sealed record AgentSettings(Uri ProjectEndpoint, string ModelDeployment)
{
    public static AgentSettings FromEnvironment(Func<string, string?> getVariable)
    {
        var endpoint = getVariable("FOUNDRY_PROJECT_ENDPOINT");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                "Set FOUNDRY_PROJECT_ENDPOINT to your HTTPS Foundry project endpoint.");
        }

        var model = getVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME");
        if (string.IsNullOrWhiteSpace(model))
        {
            throw new InvalidOperationException(
                "Set AZURE_AI_MODEL_DEPLOYMENT_NAME to an existing model deployment name.");
        }

        return new AgentSettings(uri, model.Trim());
    }
}
