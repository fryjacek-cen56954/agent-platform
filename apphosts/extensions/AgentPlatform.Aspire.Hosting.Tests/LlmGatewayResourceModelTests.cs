using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentPlatform.Aspire.Hosting.Tests;

public sealed class LlmGatewayResourceModelTests
{
    [Fact]
    public async Task GatewayResourceHasReadinessCheckAndConsumerWaitsForHealthyState()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration["LLM_GATEWAY_ALL_MODELS_KEY"] = "test-virtual-key";

        var gateway = builder.AddLlmGateway(
            "llm-gateway",
            new Uri("http://localhost:4100/v1"));
        var virtualKey = builder.AddLlmGatewayAllModelsKey();
        var consumer = builder.AddExecutable("consumer", "/usr/bin/true", ".")
            .WithLlmGateway(gateway, virtualKey);
        var unrelated = builder.AddExecutable("unrelated", "/usr/bin/true", ".");

        var healthCheck = Assert.Single(
            gateway.Resource.Annotations.OfType<HealthCheckAnnotation>());
        Assert.Equal("llm-gateway-readiness", healthCheck.Key);

        var wait = Assert.Single(
            consumer.Resource.Annotations.OfType<WaitAnnotation>());
        Assert.Same(gateway.Resource, wait.Resource);
        Assert.Equal(WaitType.WaitUntilHealthy, wait.WaitType);
        Assert.Equal(WaitBehavior.WaitOnResourceUnavailable, wait.WaitBehavior);

        var consumerEnvironment = await GetEnvironmentAsync(consumer.Resource);
        Assert.Equal("http://localhost:4100/v1", consumerEnvironment["LLM_GATEWAY_BASE_URL"]);
        Assert.Equal("test-virtual-key", consumerEnvironment["LLM_GATEWAY_ALL_MODELS_KEY"]);
        Assert.DoesNotContain("LITELLM_MASTER_KEY", consumerEnvironment.Keys);

        var unrelatedEnvironment = await GetEnvironmentAsync(unrelated.Resource);
        Assert.DoesNotContain("LLM_GATEWAY_BASE_URL", unrelatedEnvironment.Keys);
        Assert.DoesNotContain("LLM_GATEWAY_ALL_MODELS_KEY", unrelatedEnvironment.Keys);
    }

    [Fact]
    public void MissingVirtualKeyFailsBeforeResourceCanBePassedToConsumer()
    {
        var builder = DistributedApplication.CreateBuilder();

        var error = Assert.Throws<InvalidOperationException>(
            () => builder.AddLlmGatewayAllModelsKey());

        Assert.Contains("LLM_GATEWAY_ALL_MODELS_KEY", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NonSecretVirtualKeyParameterIsRejected()
    {
        var builder = DistributedApplication.CreateBuilder();
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"));
        var key = builder.AddParameter("not-secret-key", "test-value", secret: false);
        var service = builder.AddExecutable("consumer", "/usr/bin/true", ".");

        var error = Assert.Throws<ArgumentException>(() => service.WithLlmGateway(gateway, key));

        Assert.Contains("secret", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OptionalVirtualKeyParameterIsRejected()
    {
        var builder = DistributedApplication.CreateBuilder();
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"));
        var key = builder.AddParameter("optional-key", "test-value", secret: true).AsOptional();
        var service = builder.AddExecutable("consumer", "/usr/bin/true", ".");

        var error = Assert.Throws<ArgumentException>(() => service.WithLlmGateway(gateway, key));

        Assert.Contains("required", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConsumerOwnedHttpClientUsesGatewayEnvironmentContract()
    {
        var environment = new Dictionary<string, string>
        {
            ["LLM_GATEWAY_BASE_URL"] = "http://localhost:4100/v1",
            ["LLM_GATEWAY_ALL_MODELS_KEY"] = "test-virtual-key"
        };
        HttpRequestMessage? observedRequest = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            observedRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri(environment["LLM_GATEWAY_BASE_URL"].TrimEnd('/') + "/")
        };
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            environment["LLM_GATEWAY_ALL_MODELS_KEY"]);

        using var response = await httpClient.PostAsync(
            "chat/completions",
            new StringContent("{\"model\":\"copilot\",\"messages\":[]}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(observedRequest);
        Assert.Equal("http://localhost:4100/v1/chat/completions", observedRequest.RequestUri!.ToString());
        Assert.Equal(
            new AuthenticationHeaderValue("Bearer", "test-virtual-key"),
            observedRequest.Headers.Authorization);
    }

    private static async Task<Dictionary<string, string>> GetEnvironmentAsync(IResourceWithEnvironment resource)
    {
        var configuration = await ExecutionConfigurationBuilder
            .Create(resource)
            .WithEnvironmentVariablesConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
                NullLogger.Instance,
                CancellationToken.None);

        return configuration.EnvironmentVariables.ToDictionary();
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => sendAsync(request, cancellationToken);
    }
}
