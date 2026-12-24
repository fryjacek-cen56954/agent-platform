using System.Text.Json.Nodes;

namespace AtlassianConfluence.Tests;

public sealed class ConfluenceClientTests
{
    // The Markdown representation is undocumented; this fixture is an explicit assumption, not a live API sample.
    private const string Page = """
        {"id":"12345","title":"Synthetic page","version":{"number":2,"createdAt":"2026-01-02T03:04:05Z"},
         "_links":{"webui":"/spaces/TEAM/pages/12345/Example"},
         "body":{"markdown":{"representation":"markdown","value":"# Example"}}}
        """;

    [Theory]
    [InlineData("12345")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345/Example")]
    public async Task FetchesOnePageAndReturnsMarkdownAndMetadata(string input)
    {
        var browser = new FakeBrowser(new BrowserResponse(200, "application/json", Page));
        var client = new ConfluenceClient(browser, "example.atlassian.net");
        var page = await client.GetPageAsync(input, CancellationToken.None);
        Assert.Equal("12345", browser.LastId);
        Assert.Equal("12345", page.Id);
        Assert.Equal("Synthetic page", page.Title);
        Assert.Equal("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345/Example", page.Url);
        Assert.Equal(2, page.Version);
        Assert.Equal(DateTimeOffset.Parse("2026-01-02T03:04:05Z"), page.LastModified);
        Assert.Equal("# Example", page.Markdown);
    }

    [Fact]
    public async Task AcceptsEmptyMarkdownForEmptyPage()
    {
        var json = JsonNode.Parse(Page)!;
        json["body"]!["markdown"]!["value"] = "";
        var client = new ConfluenceClient(new FakeBrowser(new(200, "application/json", json.ToJsonString())), "example.atlassian.net");
        Assert.Equal("", (await client.GetPageAsync("12345", CancellationToken.None)).Markdown);
    }

    [Fact]
    public async Task RejectsMissingOrWrongRepresentationWithoutHtmlFallback()
    {
        foreach (var value in new[]
        {
            "{\"view\":{\"representation\":\"view\",\"value\":\"<p>Text</p>\"}}",
            "{\"markdown\":{\"representation\":\"view\",\"value\":\"<p>Text</p>\"}}"
        })
        {
            var json = JsonNode.Parse(Page)!;
            json["body"] = JsonNode.Parse(value);
            var client = new ConfluenceClient(new FakeBrowser(new(200, "application/json", json.ToJsonString())), "example.atlassian.net");
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPageAsync("12345", CancellationToken.None));
            Assert.Contains("Markdown", error.Message);
        }
    }

    [Theory]
    [InlineData("id")]
    [InlineData("title")]
    [InlineData("version")]
    [InlineData("_links")]
    public async Task RejectsMissingMetadata(string property)
    {
        var json = JsonNode.Parse(Page)!.AsObject();
        json.Remove(property);
        var client = new ConfluenceClient(new FakeBrowser(new(200, "application/json", json.ToJsonString())), "example.atlassian.net");
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPageAsync("12345", CancellationToken.None));
    }

    [Theory]
    [InlineData("id", "other")]
    [InlineData("title", "")]
    public async Task RejectsInvalidMetadata(string property, string value)
    {
        var json = JsonNode.Parse(Page)!.AsObject();
        json[property] = value;
        var client = new ConfluenceClient(new FakeBrowser(new(200, "application/json", json.ToJsonString())), "example.atlassian.net");
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPageAsync("12345", CancellationToken.None));
    }

    [Theory]
    [InlineData("number", "0")]
    [InlineData("number", "not-a-number")]
    [InlineData("createdAt", "not-a-date")]
    [InlineData("createdAt", "2026-01-02T03:04:05")]
    public async Task RejectsInvalidVersionMetadata(string property, string value)
    {
        var json = JsonNode.Parse(Page)!;
        json["version"]![property] = value;
        var client = new ConfluenceClient(new FakeBrowser(new(200, "application/json", json.ToJsonString())), "example.atlassian.net");
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPageAsync("12345", CancellationToken.None));
    }

    [Fact]
    public async Task RejectsForeignPageUrlInMetadata()
    {
        var json = JsonNode.Parse(Page)!;
        json["_links"]!["webui"] = "//evil.example/page";
        var client = new ConfluenceClient(new FakeBrowser(new(200, "application/json", json.ToJsonString())), "example.atlassian.net");
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPageAsync("12345", CancellationToken.None));
    }

    [Fact]
    public async Task RejectsOversizedResponseAndOutputInsteadOfTruncating()
    {
        var response = new BrowserResponse(200, "application/json", Page);
        var responseLimited = new ConfluenceClient(new FakeBrowser(response), "example.atlassian.net", new(30, 20, 1000));
        Assert.Contains("velikostní limit", (await Assert.ThrowsAsync<ConfluenceException>(
            () => responseLimited.GetPageAsync("12345", CancellationToken.None))).Message);
        var outputLimited = new ConfluenceClient(new FakeBrowser(response), "example.atlassian.net", new(30, 1000, 20));
        Assert.Contains("velikostní limit", (await Assert.ThrowsAsync<ConfluenceException>(
            () => outputLimited.GetPageAsync("12345", CancellationToken.None))).Message);
    }

    [Fact]
    public async Task ReportsTimeout()
    {
        var client = new ConfluenceClient(new SlowBrowser(), "example.atlassian.net", new(1, 1000, 1000));
        var error = await Assert.ThrowsAsync<ConfluenceException>(() => client.GetPageAsync("12345", CancellationToken.None));
        Assert.Contains("časový limit", error.Message);
    }

    [Theory]
    [InlineData(401, "authentication")]
    [InlineData(403, "permission")]
    [InlineData(404, "not_found")]
    [InlineData(429, "rate_limit")]
    [InlineData(503, "upstream")]
    public async Task ReportsHttpErrorsWithoutIncludingResponseBody(int status, string category)
    {
        var client = new ConfluenceClient(new FakeBrowser(new(status, "application/json", "sensitive-response-body")), "example.atlassian.net");
        var error = await Assert.ThrowsAsync<ConfluenceException>(() => client.GetPageAsync("12345", CancellationToken.None));
        Assert.Equal(category, error.Category);
        Assert.Equal(status, error.Status);
        Assert.Contains(status.ToString(), error.Message);
        Assert.DoesNotContain("sensitive-response-body", error.Message);
    }

    [Fact]
    public async Task ReportsNetworkFailureWithoutRawDetails()
    {
        var client = new ConfluenceClient(new FailedBrowser(), "example.atlassian.net");
        var error = await Assert.ThrowsAsync<ConfluenceException>(() => client.GetPageAsync("12345", CancellationToken.None));
        Assert.Equal("connection", error.Category);
        Assert.DoesNotContain("sensitive-details", error.Message);
    }

    private sealed class FailedBrowser : IBrowserSession
    {
        public Task<BrowserResponse> GetPageAsync(string pageId, CancellationToken cancellationToken) =>
            throw new HttpRequestException("sensitive-details");
    }

    private sealed class SlowBrowser : IBrowserSession
    {
        public async Task<BrowserResponse> GetPageAsync(string pageId, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class FakeBrowser(BrowserResponse response) : IBrowserSession
    {
        public string? LastId { get; private set; }
        public Task<BrowserResponse> GetPageAsync(string pageId, CancellationToken cancellationToken)
        {
            LastId = pageId;
            return Task.FromResult(response);
        }
    }
}
