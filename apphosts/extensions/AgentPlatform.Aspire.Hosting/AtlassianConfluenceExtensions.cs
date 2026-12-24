using Aspire.Hosting.ApplicationModel;
using AgentPlatform.Aspire.Hosting;
using Microsoft.Extensions.Configuration;

namespace Aspire.Hosting;

public static class AtlassianConfluenceExtensions
{
    private static readonly string[] ConfigurationKeys =
    [
        "CONFLUENCE_HOST", "CONFLUENCE_DEBUG_PORT", "CONFLUENCE_DEFAULT_FILE_PATH",
        "CONFLUENCE_TIMEOUT_SECONDS", "CONFLUENCE_MAX_RESPONSE_BYTES", "CONFLUENCE_MAX_OUTPUT_BYTES"
    ];

    public static IResourceBuilder<ProjectResource> AddAtlassianConfluence(
        this IDistributedApplicationBuilder builder,
        string projectPath,
        string configPath = "atlassian-confluence.json") =>
        AddAtlassianConfluence(builder, projectPath, configPath, PassSecretReader.ReadConfluenceKey);

    internal static IResourceBuilder<ProjectResource> AddAtlassianConfluence(
        this IDistributedApplicationBuilder builder,
        string projectPath,
        string configPath,
        Func<string> readMcpKey)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentNullException.ThrowIfNull(readMcpKey);

        var fullConfigPath = Path.GetFullPath(configPath, builder.AppHostDirectory);
        var fileConfiguration = new ConfigurationBuilder()
            .AddJsonFile(fullConfigPath, optional: false, reloadOnChange: false)
            .Build();
        if (fileConfiguration["CONFLUENCE_MCP_KEY"] is not null)
            throw new InvalidOperationException("MCP klíč nesmí být uložen v konfiguračním JSON souboru.");

        var mcpKey = readMcpKey();
        if (string.IsNullOrWhiteSpace(mcpKey))
            throw new InvalidOperationException("Položka v pass neobsahuje neprázdný MCP klíč na prvním řádku.");

#pragma warning disable CS0618 // The current AppHost uses Aspire project resources.
        var key = builder.AddParameter("atlassian-confluence-mcp-key", mcpKey, secret: true);
        var resource = builder.AddProject("atlassian-confluence", projectPath)
#pragma warning restore CS0618
            .WithEnvironment("CONFLUENCE_MCP_KEY", key)
            .WithEnvironment("OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT", "false")
            .WithEnvironment("OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION", "false")
            .WithEnvironment("OTEL_DOTNET_EXPERIMENTAL_HTTPCLIENT_DISABLE_URL_QUERY_REDACTION", "false")
            .WithHttpEndpoint(name: "http", env: "CONFLUENCE_MCP_PORT", isProxied: false)
            .WithUrlForEndpoint("http", url => url.Url = "/mcp");

        foreach (var setting in ConfigurationKeys)
        {
            var value = builder.Configuration[setting] ?? fileConfiguration[setting];
            if (value is not null)
                resource.WithEnvironment(setting, value);
        }

        return resource;
    }
}
