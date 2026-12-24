using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace AgentPlatform.Aspire.Hosting.Tests;

public sealed class AtlassianConfluenceResourceModelTests
{
    [Fact]
    public async Task RegistersProjectAndHttpEndpointWithoutTakingOwnershipOfGateway()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration["Parameters:atlassian-confluence-mcp-key"] = "stale-secret";
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"), () => "test-master-key");
        var projectPath = Path.GetFullPath(
            "../../../../../../services/AtlassianConfluence/AtlassianConfluence.csproj",
            AppContext.BaseDirectory);
        var confluence = builder.AddAtlassianConfluence(projectPath, ConfigurationPath(), () => "test-mcp-secret");

        Assert.Equal("atlassian-confluence", confluence.Resource.Name);
        var endpoint = Assert.Single(confluence.Resource.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal("http", endpoint.Name);
        Assert.False(endpoint.IsProxied);
        var urls = new List<ResourceUrlAnnotation>
        {
            new() { Url = "http://localhost:1234", Endpoint = confluence.GetEndpoint("http") }
        };
        var context = new ResourceUrlsCallbackContext(
            new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
            confluence.Resource, urls, CancellationToken.None);
        foreach (var callback in confluence.Resource.Annotations.OfType<ResourceUrlsCallbackAnnotation>())
        {
            await callback.Callback(context);
        }
        Assert.Equal("/mcp", Assert.Single(urls).Url);
        Assert.IsNotType<ProjectResource>(gateway.Resource);
        Assert.Equal("http://localhost:4100/v1/", gateway.Resource.ApiBaseUrl.ToString());
        var secret = Assert.Single(builder.Resources.OfType<ParameterResource>(),
            resource => resource.Name == "atlassian-confluence-mcp-key");
        Assert.True(secret.Secret);
        Assert.Equal("test-mcp-secret", await secret.GetValueAsync(CancellationToken.None));
        Assert.DoesNotContain(confluence.Resource.Annotations,
            annotation => annotation.ToString()?.Contains("test-mcp-secret", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task LoadsJsonSettingsAndHonorsExplicitOverrides()
    {
        var configPath = Path.Combine(Path.GetTempPath(), $"confluence-config-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(configPath, """
            {
              "CONFLUENCE_HOST": "from-json.example",
              "CONFLUENCE_DEBUG_PORT": 9444,
              "CONFLUENCE_DEFAULT_FILE_PATH": "/tmp/synthetic-page.md",
              "CONFLUENCE_TIMEOUT_SECONDS": 25,
              "CONFLUENCE_MAX_RESPONSE_BYTES": 123456,
              "CONFLUENCE_MAX_OUTPUT_BYTES": 12345
            }
            """);
        try
        {
            var builder = DistributedApplication.CreateBuilder();
            builder.Configuration["Parameters:atlassian-confluence-mcp-key"] = "test-mcp-secret";
            builder.Configuration["CONFLUENCE_HOST"] = "override.example";
            foreach (var name in new[]
            {
                "CONFLUENCE_DEBUG_PORT", "CONFLUENCE_DEFAULT_FILE_PATH", "CONFLUENCE_TIMEOUT_SECONDS",
                "CONFLUENCE_MAX_RESPONSE_BYTES", "CONFLUENCE_MAX_OUTPUT_BYTES"
            })
                builder.Configuration[name] = null;

            var projectPath = Path.GetFullPath(
                "../../../../../../services/AtlassianConfluence/AtlassianConfluence.csproj",
                AppContext.BaseDirectory);
            var resource = builder.AddAtlassianConfluence(projectPath, configPath, () => "test-mcp-secret");
            var environment = new Dictionary<string, object>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var context = new EnvironmentCallbackContext(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
                resource.Resource, environment, timeout.Token);
            foreach (var callback in resource.Resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
                await callback.Callback(context);

            Assert.Equal("override.example", environment["CONFLUENCE_HOST"]);
            Assert.Equal("9444", environment["CONFLUENCE_DEBUG_PORT"]);
            Assert.Equal("/tmp/synthetic-page.md", environment["CONFLUENCE_DEFAULT_FILE_PATH"]);
            Assert.Equal("25", environment["CONFLUENCE_TIMEOUT_SECONDS"]);
            Assert.Equal("123456", environment["CONFLUENCE_MAX_RESPONSE_BYTES"]);
            Assert.Equal("12345", environment["CONFLUENCE_MAX_OUTPUT_BYTES"]);
        }
        finally
        {
            File.Delete(configPath);
        }
    }

    [Fact]
    public void RejectsMcpKeyInJsonWithoutRevealingIt()
    {
        var configPath = Path.Combine(Path.GetTempPath(), $"confluence-config-{Guid.NewGuid():N}.json");
        File.WriteAllText(configPath, """{"CONFLUENCE_MCP_KEY":"synthetic-do-not-display"}""");
        try
        {
            var builder = DistributedApplication.CreateBuilder();
            var error = Assert.Throws<InvalidOperationException>(() => builder.AddAtlassianConfluence("unused.csproj", configPath));
            Assert.DoesNotContain("synthetic-do-not-display", error.Message);
        }
        finally
        {
            File.Delete(configPath);
        }
    }

    private static string ConfigurationPath() => Path.GetFullPath(
        "../../../../../../apphosts/AgentPlatform.AppHost/atlassian-confluence.json",
        AppContext.BaseDirectory);
}
