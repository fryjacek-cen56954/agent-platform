using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AtlassianConfluence;

public sealed record ConfluencePage(string Id, string Title, string Url, int Version, DateTimeOffset LastModified, string Markdown);

public sealed class ConfluenceException(string category, string message, int? status = null) : InvalidOperationException(message)
{
    public string Category { get; } = category;
    public int? Status { get; } = status;
}

public sealed record ConfluenceLimits(int TimeoutSeconds = 30, int MaxResponseBytes = 5_000_000, int MaxOutputBytes = 1_000_000)
{
    public void Validate()
    {
        if (TimeoutSeconds is < 1 or > 600 || MaxResponseBytes is < 1 or > 20_000_000 || MaxOutputBytes is < 1 or > 20_000_000)
            throw new InvalidOperationException("Neplatná konfigurace limitů Confluence.");
    }
}

public sealed class ConfluenceClient(IBrowserSession browser, string host, ConfluenceLimits? configuredLimits = null)
{
    public async Task<ConfluencePage> GetPageAsync(string input, CancellationToken cancellationToken)
    {
        var limits = configuredLimits ?? new ConfluenceLimits();
        limits.Validate();
        var id = PageIdentifier.Parse(input, host);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(limits.TimeoutSeconds));
        BrowserResponse response;
        try
        {
            response = await browser.GetPageAsync(id, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ConfluenceException("timeout", "Vypršel časový limit požadavku na Confluence.");
        }
        catch (HttpRequestException)
        {
            throw new ConfluenceException("connection", "Nelze se připojit k ladicímu prohlížeči.");
        }
        catch (System.Net.WebSockets.WebSocketException)
        {
            throw new ConfluenceException("connection", "Spojení s ladicím prohlížečem selhalo.");
        }
        catch (JsonException)
        {
            throw new ConfluenceException("invalid_response", "Ladicí prohlížeč vrátil neplatnou odpověď.");
        }
        if (response.Status == 413 || Encoding.UTF8.GetByteCount(response.Body) > limits.MaxResponseBytes)
            throw new ConfluenceException("limit", "Odpověď Confluence překročila velikostní limit.", response.Status == 413 ? 413 : null);
        if (response.Status is < 200 or >= 300)
        {
            var (category, description) = response.Status switch
            {
                401 => ("authentication", "Přihlášení je neplatné nebo vypršelo; přihlaste se znovu v prohlížeči."),
                403 => ("permission", "Přístup ke stránce byl odmítnut."),
                404 => ("not_found", "Stránka nebyla nalezena nebo není přístupná."),
                429 => ("rate_limit", "Confluence omezila počet požadavků."),
                _ => ("upstream", "Požadavek na Confluence selhal.")
            };
            throw new ConfluenceException(category, $"{description} HTTP {response.Status}.", response.Status);
        }
        if (!response.ContentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
            throw new ConfluenceException("invalid_response", "Confluence nevrátila JSON; ověřte přihlášení v prohlížeči.", response.Status);
        var page = ParsePage(response.Body, id, host);
        if (JsonSerializer.SerializeToUtf8Bytes(page).Length > limits.MaxOutputBytes)
            throw new ConfluenceException("limit", "Výstup překročil velikostní limit.");
        return page;
    }

    internal static ConfluencePage ParsePage(string body, string expectedId, string host)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (!root.TryGetProperty("body", out var bodies)
                || !bodies.TryGetProperty("markdown", out var markdown)
                || !markdown.TryGetProperty("representation", out var representation)
                || representation.GetString() != "markdown"
                || !markdown.TryGetProperty("value", out var markdownValue)
                || markdownValue.ValueKind != JsonValueKind.String)
                throw new InvalidOperationException("Confluence nevrátila platnou reprezentaci Markdown.");

            var id = RequiredString(root, "id");
            if (id != expectedId)
                throw new InvalidOperationException("Neplatné metadata: id.");
            var title = RequiredString(root, "title");
            if (!root.TryGetProperty("version", out var versionElement)
                || !versionElement.TryGetProperty("number", out var number)
                || !number.TryGetInt32(out var version) || version < 1)
                throw new InvalidOperationException("Neplatné metadata: version.number.");
            var time = RequiredString(versionElement, "createdAt");
            if (!Regex.IsMatch(time, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant)
                || !DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var updated))
                throw new InvalidOperationException("Neplatné metadata: version.createdAt.");
            if (!root.TryGetProperty("_links", out var links))
                throw new InvalidOperationException("Neplatné metadata: _links.webui.");
            var path = RequiredString(links, "webui");
            if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\'))
                throw new InvalidOperationException("Neplatné metadata: _links.webui.");
            var wikiPath = path.StartsWith("/wiki/", StringComparison.Ordinal) ? path : "/wiki" + path;
            var url = new Uri(new Uri($"https://{host}"), wikiPath);
            if (!string.Equals(url.Host, host, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Neplatné metadata: _links.webui.");

            return new ConfluencePage(id, title, url.ToString(), version, updated, markdownValue.GetString()!);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Confluence vrátila neplatnou JSON odpověď.");
        }
        catch (InvalidOperationException exception) when (!exception.Message.StartsWith("Confluence ") && !exception.Message.StartsWith("Neplatné metadata:"))
        {
            throw new InvalidOperationException("Confluence vrátila neplatnou strukturu odpovědi.");
        }
    }

    private static string RequiredString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidOperationException($"Neplatné metadata: {property}.");
        return value.GetString()!;
    }
}
