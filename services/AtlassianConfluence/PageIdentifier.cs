using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace AtlassianConfluence;

public static partial class PageIdentifier
{
    [GeneratedRegex("^[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex NumericId();

    [GeneratedRegex(@"^/wiki/spaces/[^/]+/pages/([0-9]+)(?:/[^/]*)?/?$", RegexOptions.CultureInvariant)]
    private static partial Regex PagePath();

    public static string Parse(string value, string configuredHost)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(configuredHost);
        if (value.Length > 4096)
            throw InvalidInput();
        if (NumericId().IsMatch(value))
            return value;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var url)
            || url.Scheme != Uri.UriSchemeHttps
            || !string.Equals(url.Host, configuredHost, StringComparison.OrdinalIgnoreCase)
            || !url.IsDefaultPort
            || !string.IsNullOrEmpty(url.UserInfo)
            || value.Contains('\\')
            || value.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            || value.Contains("%5c", StringComparison.OrdinalIgnoreCase)
            || value.Contains("%2e", StringComparison.OrdinalIgnoreCase))
            throw InvalidInput();

        var query = QueryHelpers.ParseQuery(url.Query);
        var match = PagePath().Match(url.AbsolutePath);
        if (match.Success && !query.ContainsKey("pageId"))
            return match.Groups[1].Value;

        if (url.AbsolutePath == "/wiki/pages/viewpage.action"
            && query.TryGetValue("pageId", out var ids)
            && ids.Count == 1
            && ids[0] is { } id
            && NumericId().IsMatch(id))
            return id;

        throw InvalidInput();
    }

    private static ArgumentException InvalidInput() =>
        new("Zadejte číselné ID nebo podporovanou HTTPS URL stránky nakonfigurovaného hostitele.");
}
