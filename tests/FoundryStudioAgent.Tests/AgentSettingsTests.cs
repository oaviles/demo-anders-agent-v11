using StudioAgent;
using Xunit;

namespace FoundryStudioAgent.Tests;

public class AgentSettingsTests
{
    [Theory]
    [InlineData(null, "model")]
    [InlineData("http://example.test/api/projects/demo", "model")]
    [InlineData("not-a-url", "model")]
    [InlineData("https://example.test/api/projects/demo", null)]
    [InlineData("https://example.test/api/projects/demo", " ")]
    public void MissingOrInvalidConfigurationFailsAtStartup(string? endpoint, string? model)
    {
        Assert.Throws<InvalidOperationException>(() => AgentSettings.FromEnvironment(
            name => name == "FOUNDRY_PROJECT_ENDPOINT" ? endpoint : model));
    }
}
