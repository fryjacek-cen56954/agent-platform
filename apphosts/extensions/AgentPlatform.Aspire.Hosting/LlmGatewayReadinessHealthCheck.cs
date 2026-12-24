using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgentPlatform.Aspire.Hosting;

/// <summary>
/// Checks LiteLLM readiness through the shared llm-gateway endpoint.
/// </summary>
public sealed class LlmGatewayReadinessHealthCheck(
    HttpClient httpClient,
    Uri readinessUrl,
    string? masterKey,
    TimeSpan? requestTimeout = null,
    string? missingMasterKeyReason = null) : IHealthCheck
{
    private readonly TimeSpan _requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(masterKey))
        {
            return HealthCheckResult.Unhealthy(missingMasterKeyReason ?? "LITELLM_MASTER_KEY is not configured.");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(_requestTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, readinessUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", masterKey);

        try
        {
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutSource.Token);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return HealthCheckResult.Unhealthy(
                    $"LiteLLM readiness returned HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeoutSource.Token);
            using var document = await JsonDocument.ParseAsync(
                stream,
                cancellationToken: timeoutSource.Token);

            var root = document.RootElement;
            var status = ReadString(root, "status");
            var database = ReadString(root, "db");

            return string.Equals(status, "healthy", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(database, "connected", StringComparison.OrdinalIgnoreCase)
                ? HealthCheckResult.Healthy("LiteLLM and its database are ready.")
                : HealthCheckResult.Unhealthy("LiteLLM or its database is not ready.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("LiteLLM readiness request timed out.");
        }
        catch (HttpRequestException)
        {
            return HealthCheckResult.Unhealthy("LiteLLM readiness endpoint could not be reached.");
        }
        catch (JsonException)
        {
            return HealthCheckResult.Unhealthy("LiteLLM returned an invalid readiness response.");
        }
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }
}
