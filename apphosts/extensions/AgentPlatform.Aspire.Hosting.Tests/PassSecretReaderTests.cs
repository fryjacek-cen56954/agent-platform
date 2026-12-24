using AgentPlatform.Aspire.Hosting;

namespace AgentPlatform.Aspire.Hosting.Tests;

public sealed class PassSecretReaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"pass-test-{Guid.NewGuid():N}");

    public PassSecretReaderTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void ReadsOnlyTheFirstLineOfTheRequestedPassEntry()
    {
        if (OperatingSystem.IsWindows()) return;
        var executable = CreatePass("""
            [ "$1" = "show" ] && [ "$2" = "agent-platform/atlassian/confluence/mcp-key" ] || exit 2
            printf 'synthetic-key\nadditional metadata\n'
            """);
        Assert.Equal("synthetic-key", PassSecretReader.Read(executable, PassSecretReader.ConfluenceKeyPath));
    }

    [Fact]
    public void ReportsFailureWithoutLeakingOutputOrUsingPartialValue()
    {
        if (OperatingSystem.IsWindows()) return;
        var executable = CreatePass("""
            printf 'synthetic-partial-secret\n'
            printf 'synthetic-stderr-secret\n' >&2
            exit 1
            """);
        var error = Assert.Throws<InvalidOperationException>(() => PassSecretReader.Read(executable, PassSecretReader.ConfluenceKeyPath));
        Assert.Contains(PassSecretReader.ConfluenceKeyPath, error.Message);
        Assert.DoesNotContain("synthetic-partial-secret", error.Message);
        Assert.DoesNotContain("synthetic-stderr-secret", error.Message);
    }

    [Fact]
    public void RejectsEmptyFirstLineEvenWhenLaterLinesArePresent()
    {
        if (OperatingSystem.IsWindows()) return;
        var executable = CreatePass("printf '\\nnot-a-key\\n'");
        var error = Assert.Throws<InvalidOperationException>(() => PassSecretReader.Read(executable, PassSecretReader.ConfluenceKeyPath));
        Assert.Contains("první řádek", error.Message);
        Assert.DoesNotContain("not-a-key", error.Message);
    }

    [Fact]
    public void ReportsMissingExecutableWithoutLeakingDetails()
    {
        var error = Assert.Throws<InvalidOperationException>(() => PassSecretReader.Read(Path.Combine(_directory, "missing-pass"), PassSecretReader.ConfluenceKeyPath));
        Assert.Contains("pass", error.Message);
    }

    [Fact]
    public void ReadsLiteLlmMasterKeyFromItsOwnPassEntry()
    {
        if (OperatingSystem.IsWindows()) return;
        var executable = CreatePass("""
            [ "$1" = "show" ] && [ "$2" = "ai/litellm/master-key" ] || exit 2
            printf 'synthetic-master-key\nother data\n'
            """);
        Assert.Equal("synthetic-master-key", PassSecretReader.Read(executable, PassSecretReader.LiteLlmMasterKeyPath));
    }

    private string CreatePass(string body)
    {
        if (OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        var path = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
