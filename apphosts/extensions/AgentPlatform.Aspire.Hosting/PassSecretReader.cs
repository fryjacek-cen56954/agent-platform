using System.ComponentModel;
using System.Diagnostics;

namespace AgentPlatform.Aspire.Hosting;

internal static class PassSecretReader
{
    internal const string ConfluenceKeyPath = "agent-platform/atlassian/confluence/mcp-key";
    internal const string LiteLlmMasterKeyPath = "ai/litellm/master-key";

    internal static string ReadConfluenceKey() => Read("pass", ConfluenceKeyPath);
    internal static string ReadLiteLlmMasterKey() => Read("pass", LiteLlmMasterKeyPath);

    internal static string Read(string executable, string entryPath) => ReadAsync(executable, entryPath).GetAwaiter().GetResult();

    private static async Task<string> ReadAsync(string executable, string entryPath)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("show");
        start.ArgumentList.Add(entryPath);

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException($"Nelze spustit pass pro načtení položky {entryPath}.");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            var output = ReadFirstLineAndDrainAsync(process.StandardOutput, timeout.Token);
            var errors = DrainAsync(process.StandardError, timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var firstLine = await output;
            await errors;

            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Nepodařilo se načíst položku {entryPath} z pass.");
            if (string.IsNullOrWhiteSpace(firstLine))
                throw new InvalidOperationException($"Položka {entryPath} v pass nemá neprázdný první řádek.");
            return firstLine;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            throw new InvalidOperationException($"Načítání položky {entryPath} z pass překročilo časový limit.");
        }
        catch (IOException)
        {
            throw new InvalidOperationException($"Nepodařilo se přečíst položku {entryPath} z pass.");
        }
    }

    private static async Task<string?> ReadFirstLineAndDrainAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var firstLine = await reader.ReadLineAsync(cancellationToken);
        await DrainAsync(reader, cancellationToken);
        return firstLine;
    }

    private static async Task DrainAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var buffer = new char[1024];
        while (await reader.ReadAsync(buffer, cancellationToken) != 0) { }
    }
}
