#:project ../extensions/AgentPlatform.Aspire.Hosting/AgentPlatform.Aspire.Hosting.csproj
#:package YamlDotNet@18.1.2
#:package Aspire.Hosting.AppHost@17.0.2
#:package Aspire.Hosting.Dotnet@17.0.2

var builder = DistributedApplication.CreateBuilder(args);

var llmGatewayBaseUrl = builder.Configuration["LLM_GATEWAY_BASE_URL"] ?? "http://localhost:4100/v1";
builder.AddLlmGateway("llm-gateway", new Uri(llmGatewayBaseUrl));
builder.AddAtlassianConfluence("../../services/AtlassianConfluence/AtlassianConfluence.csproj");

builder.Build().Run();
