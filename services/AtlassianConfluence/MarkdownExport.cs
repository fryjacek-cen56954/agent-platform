using System.Text;

namespace AtlassianConfluence;

public sealed record SavedFile(string Path, string Status);
public sealed record MarkdownExportResult(ConfluencePage Page, SavedFile? SavedFile);

public sealed class MarkdownExport(ConfluenceClient client, string? defaultPath)
{
    public async Task<MarkdownExportResult> RunAsync(
        string page, bool save, string? path, bool overwrite, CancellationToken cancellationToken)
    {
        string? destination = null;
        if (save)
        {
            destination = path ?? defaultPath;
            if (string.IsNullOrWhiteSpace(destination) || !Path.IsPathFullyQualified(destination)
                || string.IsNullOrWhiteSpace(Path.GetFileName(destination)))
                throw new ConfluenceException("invalid_path", "Pro uložení je nutná úplná cesta k souboru.");
        }

        var result = await client.GetPageAsync(page, cancellationToken);
        var saved = destination is null ? null : await SaveAsync(destination, result.Markdown, overwrite, cancellationToken);
        return new MarkdownExportResult(result, saved);
    }

    private static async Task<SavedFile> SaveAsync(string destination, string markdown, bool overwrite, CancellationToken ct)
    {
        var parent = Path.GetDirectoryName(destination)!;
        var temp = Path.Combine(parent, $".confluence-{Guid.NewGuid():N}.tmp");
        var createdTemporary = false;
        var createdDestination = false;
        try
        {
            try
            {
                await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
                createdDestination = true;
                await target.WriteAsync(Encoding.UTF8.GetBytes(markdown), ct);
                await target.FlushAsync(ct);
                return new SavedFile(destination, "created");
            }
            catch (IOException) when (!createdDestination && File.Exists(destination))
            {
                if (!overwrite)
                    throw new ConfluenceException("file_exists", "Cílový soubor již existuje; přepis není povolen.");
            }

            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                createdTemporary = true;
                var bytes = Encoding.UTF8.GetBytes(markdown);
                await stream.WriteAsync(bytes, ct);
                await stream.FlushAsync(ct);
            }
            File.Move(temp, destination, overwrite: true);
            createdTemporary = false;
            return new SavedFile(destination, "overwritten");
        }
        catch (ConfluenceException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ConfluenceException("write_error", "Soubor nelze uložit; ověřte cílovou cestu a oprávnění.");
        }
        finally
        {
            if (createdTemporary)
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
