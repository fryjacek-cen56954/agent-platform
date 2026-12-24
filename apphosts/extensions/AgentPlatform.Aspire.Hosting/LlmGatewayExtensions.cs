using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using AgentPlatform.Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>
/// Registration extensions for the externally managed LiteLLM gateway.
/// </summary>
public static class LlmGatewayExtensions
{
    /// <summary>
    /// Adds the virtual model key from <c>LLM_GATEWAY_ALL_MODELS_KEY</c> as a required,
    /// secret Aspire parameter.
    /// </summary>
    public static IResourceBuilder<ParameterResource> AddLlmGatewayAllModelsKey(
        this IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (string.IsNullOrWhiteSpace(builder.Configuration["LLM_GATEWAY_ALL_MODELS_KEY"]))
        {
            throw new InvalidOperationException(
                "LLM_GATEWAY_ALL_MODELS_KEY must be set in the AppHost process environment.");
        }

        return builder
            .AddParameterFromConfiguration(
                "llm-gateway-all-models-key",
                "LLM_GATEWAY_ALL_MODELS_KEY",
                secret: true)
            .AsRequired();
    }

    /// <summary>
    /// Adds the shared LiteLLM API endpoint as a custom resource. The Aspire AppHost
    /// references the existing llm-gateway Compose stack but does not own its lifecycle.
    /// </summary>
    public static IResourceBuilder<AgentPlatform.Aspire.Hosting.LlmGatewayResource> AddLlmGateway(
        this IDistributedApplicationBuilder builder,
        string name,
        Uri apiBaseUrl) =>
        AddLlmGateway(builder, name, apiBaseUrl, PassSecretReader.ReadLiteLlmMasterKey);

    internal static IResourceBuilder<AgentPlatform.Aspire.Hosting.LlmGatewayResource> AddLlmGateway(
        this IDistributedApplicationBuilder builder,
        string name,
        Uri apiBaseUrl,
        Func<string> readMasterKey)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(apiBaseUrl);
        ArgumentNullException.ThrowIfNull(readMasterKey);

        var resource = new AgentPlatform.Aspire.Hosting.LlmGatewayResource(name, apiBaseUrl);
        var healthCheckName = $"{name}-readiness";
        string? masterKey;
        string? keyError = null;
        try
        {
            masterKey = readMasterKey();
            if (string.IsNullOrWhiteSpace(masterKey))
                throw new InvalidOperationException("Master key is empty.");
        }
        catch (InvalidOperationException)
        {
            masterKey = null;
            keyError = $"LITELLM_MASTER_KEY could not be read from pass ({PassSecretReader.LiteLlmMasterKeyPath}).";
        }

        builder.Services.AddHttpClient(healthCheckName, client =>
        {
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        builder.Services.AddHealthChecks().Add(new HealthCheckRegistration(
            healthCheckName,
            serviceProvider => new AgentPlatform.Aspire.Hosting.LlmGatewayReadinessHealthCheck(
                serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(healthCheckName),
                resource.ReadinessUrl,
                masterKey,
                missingMasterKeyReason: keyError),
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"],
            timeout: TimeSpan.FromSeconds(10)));

        return builder.AddResource(resource)
            .WithInitialState(new CustomResourceSnapshot
            {
                ResourceType = "LLM Gateway (LiteLLM)",
                CreationTimeStamp = DateTime.UtcNow,
                State = KnownResourceStates.Running,
                StartTimeStamp = DateTime.UtcNow,
                Properties =
                [
                    new("Endpoint", resource.ApiBaseUrl.ToString())
                ]
            })
            .WithHealthCheck(healthCheckName);
    }

    /// <summary>
    /// Adds the shared LiteLLM endpoint and secret model key to a dependent service,
    /// and holds the service until the gateway is healthy.
    /// </summary>
    public static IResourceBuilder<T> WithLlmGateway<T>(
        this IResourceBuilder<T> service,
        IResourceBuilder<AgentPlatform.Aspire.Hosting.LlmGatewayResource> gateway,
        IResourceBuilder<ParameterResource> allModelsKey)
        where T : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(allModelsKey);

        if (!allModelsKey.Resource.Secret)
        {
            throw new ArgumentException(
                "LLM_GATEWAY_ALL_MODELS_KEY must be an Aspire secret parameter.",
                nameof(allModelsKey));
        }

        if (!allModelsKey.Resource.Required)
        {
            throw new ArgumentException(
                "LLM_GATEWAY_ALL_MODELS_KEY must be a required Aspire parameter.",
                nameof(allModelsKey));
        }

        return service
            .WithEnvironment("LLM_GATEWAY_BASE_URL", gateway.Resource.ApiBaseUrl.ToString().TrimEnd('/'))
            .WithEnvironment("LLM_GATEWAY_ALL_MODELS_KEY", allModelsKey)
            .WaitFor(gateway, WaitBehavior.WaitOnResourceUnavailable);
    }
}
