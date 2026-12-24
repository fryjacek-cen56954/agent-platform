using System.Text.Json;
using System.Reflection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AtlassianConfluence.Tests;

public sealed class MarkdownExportTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "confluence-test-" + Guid.NewGuid().ToString("N"));
    private const string Page = """
        {"id":"12345","title":"Synthetic","version":{"number":1,"createdAt":"2026-01-02T03:04:05Z"},
        "_links":{"webui":"/spaces/X/pages/12345"},"body":{"markdown":{"representation":"markdown","value":"# Synthetic"}}}
        """;

    public MarkdownExportTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public async Task DoesNotWriteUnlessRequested()
    {
        var target = Path.Combine(_directory, "default.md");
        var result = await Export(target).RunAsync("12345", false, null, false, CancellationToken.None);
        Assert.Null(result.SavedFile);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task UsesClientPathInsteadOfDefault()
    {
        var fallback = Path.Combine(_directory, "default.md");
        var target = Path.Combine(_directory, "client.md");
        var result = await Export(fallback).RunAsync("12345", true, target, false, CancellationToken.None);
        Assert.False(File.Exists(fallback));
        Assert.Equal(target, result.SavedFile!.Path);
        Assert.Equal("created", result.SavedFile.Status);
        Assert.Equal("# Synthetic", await File.ReadAllTextAsync(target));
    }

    [Fact]
    public async Task UsesConfiguredPathWhenClientOmitsPath()
    {
        var target = Path.Combine(_directory, "default.md");
        var result = await Export(target).RunAsync("12345", true, null, false, CancellationToken.None);
        Assert.Equal("created", result.SavedFile!.Status);
        Assert.Equal("# Synthetic", await File.ReadAllTextAsync(target));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative.md")]
    public async Task RejectsMissingOrRelativePaths(string? path)
    {
        var error = await Assert.ThrowsAsync<ConfluenceException>(() => Export(null).RunAsync("12345", true, path, false, CancellationToken.None));
        Assert.Equal("invalid_path", error.Category);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task CreatesOrOverwritesAsRequested(bool exists, bool overwrite)
    {
        var target = Path.Combine(_directory, "page.md");
        if (exists) await File.WriteAllTextAsync(target, "previous");
        var result = await Export(null).RunAsync("12345", true, target, overwrite, CancellationToken.None);
        Assert.Equal(exists ? "overwritten" : "created", result.SavedFile!.Status);
        Assert.Equal("# Synthetic", await File.ReadAllTextAsync(target));
    }

    [Fact]
    public async Task ExistingFileIsPreservedWhenOverwriteIsFalse()
    {
        var target = Path.Combine(_directory, "page.md");
        await File.WriteAllTextAsync(target, "previous");
        var error = await Assert.ThrowsAsync<ConfluenceException>(() => Export(null).RunAsync("12345", true, target, false, CancellationToken.None));
        Assert.Equal("file_exists", error.Category);
        Assert.Equal("previous", await File.ReadAllTextAsync(target));
        Assert.Single(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task ConcurrentCreationWithoutOverwriteHasOnlyOneWinner()
    {
        var target = Path.Combine(_directory, "page.md");
        async Task<bool> Attempt()
        {
            try { await Export(null).RunAsync("12345", true, target, false, CancellationToken.None); return true; }
            catch (ConfluenceException error) when (error.Category == "file_exists") { return false; }
        }
        var outcomes = await Task.WhenAll(Attempt(), Attempt());
        Assert.Single(outcomes, value => value);
        Assert.Equal("# Synthetic", await File.ReadAllTextAsync(target));
    }

    [Fact]
    public async Task ReportsWriteErrorsAndNeverSavesInvalidPage()
    {
        var target = Path.Combine(_directory, "missing", "page.md");
        var error = await Assert.ThrowsAsync<ConfluenceException>(() => Export(null).RunAsync("12345", true, target, false, CancellationToken.None));
        Assert.Equal("write_error", error.Category);
        var invalidTarget = Path.Combine(_directory, "invalid.md");
        await File.WriteAllTextAsync(invalidTarget, "previous");
        var invalid = new MarkdownExport(new ConfluenceClient(new Browser("{}"), "example.atlassian.net"), null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => invalid.RunAsync("12345", true, invalidTarget, true, CancellationToken.None));
        Assert.Equal("previous", await File.ReadAllTextAsync(invalidTarget));
    }

    [Fact]
    public async Task ReportsMissingWritePermissions()
    {
        if (OperatingSystem.IsWindows()) return;
        var locked = Path.Combine(_directory, "locked");
        Directory.CreateDirectory(locked);
        try
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            var error = await Assert.ThrowsAsync<ConfluenceException>(() =>
                Export(null).RunAsync("12345", true, Path.Combine(locked, "page.md"), false, CancellationToken.None));
            Assert.Equal("write_error", error.Category);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task McpToolReturnsDocumentedJsonAndDefaultsToNoDiskWrite()
    {
        var target = Path.Combine(_directory, "default.md");
        var tool = new ConfluenceTools(Export(target));
        var result = await tool.GetPageAsync("12345");
        Assert.False(result.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        using var json = JsonDocument.Parse(text);
        Assert.Equal("12345", json.RootElement.GetProperty("page").GetProperty("id").GetString());
        Assert.Equal("# Synthetic", json.RootElement.GetProperty("page").GetProperty("markdown").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("savedFile").ValueKind);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task McpToolReportsFileConflictWithoutOverwritingByDefault()
    {
        var target = Path.Combine(_directory, "default.md");
        await File.WriteAllTextAsync(target, "previous");
        var result = await new ConfluenceTools(Export(target)).GetPageAsync("12345", save: true);
        Assert.True(result.IsError);
        using var json = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
        Assert.Equal("file_exists", json.RootElement.GetProperty("error").GetString());
        Assert.Equal("previous", await File.ReadAllTextAsync(target));
    }

    [Fact]
    public void WritableMcpToolIsNotAdvertisedAsReadOnly()
    {
        var tool = typeof(ConfluenceTools).GetMethod(nameof(ConfluenceTools.GetPageAsync))!
            .GetCustomAttribute<McpServerToolAttribute>();
        Assert.NotNull(tool);
        Assert.False(tool.ReadOnly);
        Assert.True(tool.Destructive);
    }

    private static MarkdownExport Export(string? defaultPath) =>
        new(new ConfluenceClient(new Browser(Page), "example.atlassian.net"), defaultPath);

    private sealed class Browser(string body) : IBrowserSession
    {
        public Task<BrowserResponse> GetPageAsync(string pageId, CancellationToken cancellationToken) =>
            Task.FromResult(new BrowserResponse(200, "application/json", body));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
