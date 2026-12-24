using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>
/// Registration extensions for the externally managed LiteLLM gateway.
/// </summary>
public static class LlmGatewayExtensions
{
    /// <summary>
    /// Adds the shared LiteLLM API endpoint as a custom resource. The Aspire AppHost
    /// references the existing llm-gateway Compose stack but does not own its lifecycle.
    /// </summary>
    public static IResourceBuilder<AgentPlatform.Aspire.Hosting.LlmGatewayResource> AddLlmGateway(
        this IDistributedApplicationBuilder builder,
        string name,
        Uri apiBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(apiBaseUrl);

        var resource = new AgentPlatform.Aspire.Hosting.LlmGatewayResource(name, apiBaseUrl);
        var healthCheckName = $"{name}-readiness";
        var masterKey = builder.Configuration["LITELLM_MASTER_KEY"];

        builder.Services.AddHttpClient(healthCheckName, client =>
        {
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        builder.Services.AddHealthChecks().Add(new HealthCheckRegistration(
            healthCheckName,
            serviceProvider => new AgentPlatform.Aspire.Hosting.LlmGatewayReadinessHealthCheck(
                serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(healthCheckName),
                resource.ReadinessUrl,
                masterKey),
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"],
            timeout: TimeSpan.FromSeconds(10)));

        return builder.AddResource(resource)
            .WithInitialState(new CustomResourceSnapshot
            {
                ResourceType = "LLM Gateway (LiteLLM)",
                CreationTimeStamp = DateTime.UtcNow,
                State = KnownResourceStates.NotStarted,
                Properties =
                [
                    new("Endpoint", resource.ApiBaseUrl.ToString())
                ]
            })
            .WithHealthCheck(healthCheckName);
    }
}
