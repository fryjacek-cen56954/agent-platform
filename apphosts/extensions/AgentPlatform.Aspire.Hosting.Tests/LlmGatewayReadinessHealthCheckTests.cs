using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AgentPlatform.Aspire.Hosting;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgentPlatform.Aspire.Hosting.Tests;

public sealed class LlmGatewayReadinessHealthCheckTests
{
    private static readonly Uri ReadinessUrl = new("http://localhost:4100/health/readiness");
    private const string TestMasterKey = "test-master-key-never-log";

    [Fact]
    public async Task HealthyResponseWithConnectedDatabaseReturnsHealthyAndSendsBearerKey()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(ReadinessUrl, request.RequestUri);
            Assert.Equal(new AuthenticationHeaderValue("Bearer", TestMasterKey), request.Headers.Authorization);

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, "healthy", "connected"));
        });
        using var client = new HttpClient(handler);
        var check = new LlmGatewayReadinessHealthCheck(client, ReadinessUrl, TestMasterKey);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.DoesNotContain(TestMasterKey, result.Description ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unhealthy", "connected")]
    [InlineData("healthy", "disconnected")]
    public async Task UnhealthyLiteLlmOrDatabaseReturnsUnhealthy(string status, string database)
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, status, database)));
        using var client = new HttpClient(handler);
        var check = new LlmGatewayReadinessHealthCheck(client, ReadinessUrl, TestMasterKey);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.DoesNotContain(TestMasterKey, result.Description ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonSuccessHttpResponseReturnsUnhealthyWithoutResponseBody()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent(TestMasterKey)
            }));
        using var client = new HttpClient(handler);
        var check = new LlmGatewayReadinessHealthCheck(client, ReadinessUrl, TestMasterKey);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.DoesNotContain(TestMasterKey, result.Description ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimeoutReturnsUnhealthyWithoutLeakingKey()
    {
        var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var check = new LlmGatewayReadinessHealthCheck(
            client,
            ReadinessUrl,
            TestMasterKey,
            TimeSpan.FromMilliseconds(50));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("timed out", result.Description, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestMasterKey, result.Description ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingMasterKeyReturnsUnhealthyWithoutSendingRequest()
    {
        var requestSent = false;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            requestSent = true;
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, "healthy", "connected"));
        });
        using var client = new HttpClient(handler);
        var check = new LlmGatewayReadinessHealthCheck(client, ReadinessUrl, " ");

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.False(requestSent);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string status, string database)
    {
        var json = $$"""{"status":"{{status}}","db":"{{database}}"}""";
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => sendAsync(request, cancellationToken);
    }
}
