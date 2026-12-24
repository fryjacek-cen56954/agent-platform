namespace AtlassianConfluence.Tests;

public sealed class PageIdentifierTests
{
    [Theory]
    [InlineData("12345", "12345")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345/Title", "12345")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345", "12345")]
    [InlineData("https://example.atlassian.net/wiki/pages/viewpage.action?pageId=12345", "12345")]
    public void AcceptsSupportedIdentifiers(string input, string expected)
    {
        Assert.Equal(expected, PageIdentifier.Parse(input, "example.atlassian.net"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12/34")]
    [InlineData("http://example.atlassian.net/wiki/spaces/TEAM/pages/12345")]
    [InlineData("https://example.atlassian.net.evil.example/wiki/spaces/TEAM/pages/12345")]
    [InlineData("https://user@example.atlassian.net/wiki/spaces/TEAM/pages/12345")]
    [InlineData("https://example.atlassian.net:444/wiki/spaces/TEAM/pages/12345")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/abc")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345?pageId=9")]
    [InlineData("https://example.atlassian.net/wiki/pages/viewpage.action?pageId=123&pageId=456")]
    [InlineData("https://example.atlassian.net/wiki/pages/viewpage.action?pageId=123%2F456")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345%2Fjunk")]
    [InlineData("https://example.atlassian.net/wiki/spaces/TEAM/pages/12345/%2e%2e/other")]
    public void RejectsUnsupportedOrAmbiguousInputs(string input)
    {
        Assert.ThrowsAny<ArgumentException>(() => PageIdentifier.Parse(input, "example.atlassian.net"));
    }
}
