using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace AgentPlatform.Aspire.Hosting.Tests;

public sealed class AtlassianConfluenceResourceModelTests
{
    [Fact]
    public async Task RegistersProjectAndHttpEndpointWithoutTakingOwnershipOfGateway()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration["Parameters:atlassian-confluence-mcp-key"] = "test-mcp-secret";
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"));
        var projectPath = Path.GetFullPath(
            "../../../../../../services/AtlassianConfluence/AtlassianConfluence.csproj",
            AppContext.BaseDirectory);
        var confluence = builder.AddAtlassianConfluence(projectPath);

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
        Assert.DoesNotContain(confluence.Resource.Annotations,
            annotation => annotation.ToString()?.Contains("test-mcp-secret", StringComparison.Ordinal) == true);
    }
}
