#:project ../extensions/AgentPlatform.Aspire.Hosting/AgentPlatform.Aspire.Hosting.csproj
#:package YamlDotNet@18.1.2
#:package Aspire.Hosting.AppHost@17.0.2
#:package Aspire.Hosting.Dotnet@17.0.2

var builder = DistributedApplication.CreateBuilder(args);

var llmGatewayBaseUrl = builder.Configuration["LLM_GATEWAY_BASE_URL"] ?? "http://localhost:4100/v1";
builder.AddLlmGateway("llm-gateway", new Uri(llmGatewayBaseUrl));
var confluence = builder.AddAtlassianConfluence("../../services/AtlassianConfluence/AtlassianConfluence.csproj")
    .WithEnvironment("CONFLUENCE_HOST", builder.Configuration["CONFLUENCE_HOST"] ?? "csas.atlassian.net");
foreach (var setting in new[]
{
    "CONFLUENCE_DEBUG_PORT", "CONFLUENCE_DEFAULT_FILE_PATH", "CONFLUENCE_TIMEOUT_SECONDS",
    "CONFLUENCE_MAX_RESPONSE_BYTES", "CONFLUENCE_MAX_OUTPUT_BYTES"
})
{
    if (builder.Configuration[setting] is { } value)
        confluence.WithEnvironment(setting, value);
}

builder.Build().Run();
