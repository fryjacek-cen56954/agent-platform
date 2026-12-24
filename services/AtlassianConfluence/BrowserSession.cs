using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AtlassianConfluence;

public sealed record BrowserResponse(int Status, string ContentType, string Body);

public interface IBrowserSession
{
    Task<BrowserResponse> GetPageAsync(string pageId, CancellationToken cancellationToken);
}

public sealed partial class BrowserSession(string host, int debugPort, int maxResponseBytes) : IBrowserSession, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    });

    [GeneratedRegex("^[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex NumericId();

    public async Task<BrowserResponse> GetPageAsync(string pageId, CancellationToken cancellationToken)
    {
        if (!NumericId().IsMatch(pageId))
            throw new ArgumentException("Neplatné ID stránky.");
        if (Uri.CheckHostName(host) != UriHostNameType.Dns || debugPort is < 1 or > 65535
            || maxResponseBytes is < 1 or > 20_000_000)
            throw new InvalidOperationException("Neplatná konfigurace prohlížečové relace.");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var list = JsonDocument.Parse(await _http.GetStringAsync(
                $"http://127.0.0.1:{debugPort}/json/list", cancellationToken));
            var tab = FindTab(list.RootElement, host, debugPort);
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(tab, cancellationToken);

            var expression = BuildExpression(host, pageId, maxResponseBytes);
            var command = JsonSerializer.SerializeToUtf8Bytes(new
            {
                id = 1,
                method = "Runtime.evaluate",
                @params = new { expression, awaitPromise = true, returnByValue = true }
            });
            await socket.SendAsync(command, WebSocketMessageType.Text, true, cancellationToken);
            using var response = await ReceiveAsync(socket, maxResponseBytes, cancellationToken);
            var root = response.RootElement;
            if (root.TryGetProperty("error", out _)
                || !root.TryGetProperty("result", out var result)
                || result.TryGetProperty("exceptionDetails", out _)
                || !result.TryGetProperty("result", out var inner)
                || !inner.TryGetProperty("value", out var value)
                || value.ValueKind != JsonValueKind.String)
                throw new ConfluenceException("session", "Požadavek v prohlížeči selhal; zkontrolujte původ záložky a přihlaste se znovu.");

            using var envelope = JsonDocument.Parse(value.GetString()!);
            var item = envelope.RootElement;
            return new BrowserResponse(
                item.GetProperty("status").GetInt32(),
                item.GetProperty("contentType").GetString() ?? "",
                item.GetProperty("body").GetString() ?? "");
        }
        finally
        {
            _gate.Release();
        }
    }

    internal static Uri FindTab(JsonElement tabs, string host, int debugPort)
    {
        foreach (var tab in tabs.EnumerateArray())
        {
            if (!tab.TryGetProperty("type", out var type) || type.GetString() != "page"
                || !tab.TryGetProperty("url", out var urlValue)
                || !Uri.TryCreate(urlValue.GetString(), UriKind.Absolute, out var url)
                || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort
                || !string.Equals(url.Host, host, StringComparison.OrdinalIgnoreCase)
                || !tab.TryGetProperty("webSocketDebuggerUrl", out var wsValue)
                || !Uri.TryCreate(wsValue.GetString(), UriKind.Absolute, out var ws)
                || ws.Scheme != "ws" || ws.Host != "127.0.0.1" || ws.Port != debugPort
                || !string.IsNullOrEmpty(ws.UserInfo)
                || !ws.AbsolutePath.StartsWith("/devtools/page/", StringComparison.Ordinal))
                continue;
            return ws;
        }
        throw new ConfluenceException("session", "Není dostupná záložka Confluence; otevřete ji a přihlaste se v prohlížeči.");
    }

    internal static string BuildExpression(string host, string pageId, int maxBytes)
    {
        var origin = JsonSerializer.Serialize($"https://{host}");
        var path = JsonSerializer.Serialize($"/wiki/api/v2/pages/{pageId}?body-format=markdown");
        return $$$"""
            (async () => {
              if (location.origin !== {{{origin}}}) throw new Error('origin');
              const response = await fetch({{{path}}}, {method:'GET', credentials:'same-origin', redirect:'error', headers:{Accept:'application/json'}});
              const reader = response.body?.getReader();
              const decoder = new TextDecoder();
              let size = 0, body = '';
              if (reader) {
                while (true) {
                  const chunk = await reader.read();
                  if (chunk.done) break;
                  size += chunk.value.byteLength;
                  if (size > {{{maxBytes}}}) { await reader.cancel(); return JSON.stringify({status:413,contentType:'',body:''}); }
                  body += decoder.decode(chunk.value, {stream:true});
                }
                body += decoder.decode();
              }
              return JSON.stringify({status:response.status,contentType:response.headers.get('content-type') || '',body});
            })()
            """;
    }

    private static async Task<JsonDocument> ReceiveAsync(ClientWebSocket socket, int maxBytes, CancellationToken ct)
    {
        var buffer = new byte[8192];
        while (true)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer, ct);
                if (part.MessageType != WebSocketMessageType.Text || message.Length + part.Count > (long)maxBytes * 6 + 65536)
                    throw new InvalidOperationException("Neplatná nebo příliš velká odpověď prohlížeče.");
                message.Write(buffer, 0, part.Count);
            } while (!part.EndOfMessage);
            var document = JsonDocument.Parse(message.ToArray());
            if (document.RootElement.TryGetProperty("id", out var id) && id.GetInt32() == 1)
                return document;
            document.Dispose();
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }
}
