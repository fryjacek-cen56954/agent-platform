using Aspire.Hosting.ApplicationModel;

namespace AgentPlatform.Aspire.Hosting;

/// <summary>
/// Describes the LiteLLM API exposed by the externally managed llm-gateway Compose stack.
/// This resource does not own or start the Compose stack.
/// </summary>
public sealed class LlmGatewayResource : Resource
{
    public LlmGatewayResource(string name, Uri apiBaseUrl) : base(name)
    {
        ArgumentNullException.ThrowIfNull(apiBaseUrl);

        if (!apiBaseUrl.IsAbsoluteUri ||
            (apiBaseUrl.Scheme != Uri.UriSchemeHttp && apiBaseUrl.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("The LiteLLM API base URL must be an absolute HTTP or HTTPS URI.", nameof(apiBaseUrl));
        }

        ApiBaseUrl = new Uri(apiBaseUrl.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
    }

    /// <summary>
    /// Gets the OpenAI-compatible API base URL served by LiteLLM, including the /v1 path.
    /// </summary>
    public Uri ApiBaseUrl { get; }

    /// <summary>
    /// Gets LiteLLM's readiness endpoint, exposed through the llm-gateway stack.
    /// </summary>
    public Uri ReadinessUrl => new(ApiBaseUrl, "/health/readiness");
}
