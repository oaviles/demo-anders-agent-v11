using System.Text.Json;
using Azure.Identity;
using ConfigureStudio;

if (args.Length != 1)
{
    Console.Error.WriteLine(
        "Usage: dotnet run --project tools\\ConfigureStudio -- <agent-name>\n" +
        "Set FOUNDRY_PROJECT_ENDPOINT before running this command.");
    return 1;
}

try
{
    using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    var configuration = new StudioEndpointConfigurator(http, new DefaultAzureCredential());
    var agentUri = await configuration.EnableAsync(
        Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT"), args[0]);

    Console.WriteLine("Activity and Responses protocols are enabled and verified.");
    Console.WriteLine($"Foundry project endpoint: {Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT")}");
    Console.WriteLine($"Copilot Studio Agent Id: {args[0]}");
    Console.WriteLine($"Agent resource: {agentUri.GetLeftPart(UriPartial.Path)}");
    return 0;
}
catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
    or HttpRequestException or AuthenticationFailedException or OperationCanceledException or JsonException)
{
    Console.Error.WriteLine($"Unable to configure the Copilot Studio connection: {exception.Message}");
    return 1;
}
