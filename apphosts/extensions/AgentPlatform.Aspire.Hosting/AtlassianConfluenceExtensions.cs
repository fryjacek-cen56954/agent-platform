using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

public static class AtlassianConfluenceExtensions
{
    public static IResourceBuilder<ProjectResource> AddAtlassianConfluence(
        this IDistributedApplicationBuilder builder,
        string projectPath)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);

#pragma warning disable CS0618 // The current AppHost uses Aspire project resources.
        var key = builder.AddParameter("atlassian-confluence-mcp-key", secret: true);
        return builder.AddProject("atlassian-confluence", projectPath)
#pragma warning restore CS0618
            .WithEnvironment("CONFLUENCE_MCP_KEY", key)
            .WithEnvironment("OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT", "false")
            .WithEnvironment("OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION", "false")
            .WithEnvironment("OTEL_DOTNET_EXPERIMENTAL_HTTPCLIENT_DISABLE_URL_QUERY_REDACTION", "false")
            .WithHttpEndpoint(name: "http", env: "CONFLUENCE_MCP_PORT", isProxied: false)
            .WithUrlForEndpoint("http", url => url.Url = "/mcp");
    }
}
