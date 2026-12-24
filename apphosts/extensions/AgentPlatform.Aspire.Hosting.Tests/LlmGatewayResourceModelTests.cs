using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AgentPlatform.Aspire.Hosting.Tests;

public sealed class LlmGatewayResourceModelTests
{
    [Fact]
    public async Task GatewayReadinessUsesMasterKeyProvidedByPassReader()
    {
        const string key = "synthetic-master-key";
        var calls = 0;
        var builder = DistributedApplication.CreateBuilder();
        builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"), () =>
        {
            calls++;
            return key;
        });
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(new AuthenticationHeaderValue("Bearer", key), request.Headers.Authorization);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"status\":\"healthy\",\"db\":\"connected\"}")
            });
        });
        using var client = new HttpClient(handler);
        builder.Services.AddSingleton<IHttpClientFactory>(new StubHttpClientFactory(client));
        using var provider = builder.Services.BuildServiceProvider();
        var registration = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(item => item.Name == "llm-gateway-readiness");
        var result = await registration.Factory(provider).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(1, calls);
        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.DoesNotContain(key, result.Description ?? "");
    }

    [Fact]
    public async Task PassFailureLeavesGatewayVisibleAndReportsUnhealthyWithoutLeakingDetails()
    {
        var builder = DistributedApplication.CreateBuilder();
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"),
            () => throw new InvalidOperationException("synthetic-secret-error"));
        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("Request should not be sent.")));
        builder.Services.AddSingleton<IHttpClientFactory>(new StubHttpClientFactory(client));
        using var provider = builder.Services.BuildServiceProvider();
        var registration = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(item => item.Name == "llm-gateway-readiness");
        var result = await registration.Factory(provider).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal("llm-gateway", gateway.Resource.Name);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("ai/litellm/master-key", result.Description);
        Assert.DoesNotContain("synthetic-secret-error", result.Description);
    }

    [Fact]
    public async Task GatewayResourceHasReadinessCheckAndConsumerWaitsForHealthyState()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration["LLM_GATEWAY_ALL_MODELS_KEY"] = "test-virtual-key";

        var gateway = builder.AddLlmGateway(
            "llm-gateway",
            new Uri("http://localhost:4100/v1"),
            () => "test-master-key");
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
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"), () => "test-master-key");
        var key = builder.AddParameter("not-secret-key", "test-value", secret: false);
        var service = builder.AddExecutable("consumer", "/usr/bin/true", ".");

        var error = Assert.Throws<ArgumentException>(() => service.WithLlmGateway(gateway, key));

        Assert.Contains("secret", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OptionalVirtualKeyParameterIsRejected()
    {
        var builder = DistributedApplication.CreateBuilder();
        var gateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"), () => "test-master-key");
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

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
