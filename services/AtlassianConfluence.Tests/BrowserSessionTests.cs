using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace AtlassianConfluence.Tests;

public sealed class BrowserSessionTests
{
    [Fact]
    public void SelectsOnlyMatchingHttpsTabAndLoopbackWebSocket()
    {
        using var tabs = JsonDocument.Parse("""
            [
              {"type":"page","url":"https://example.atlassian.net.evil.example/wiki","webSocketDebuggerUrl":"ws://127.0.0.1:9331/devtools/page/1"},
              {"type":"page","url":"http://example.atlassian.net/wiki","webSocketDebuggerUrl":"ws://127.0.0.1:9331/devtools/page/2"},
              {"type":"page","url":"https://example.atlassian.net/wiki","webSocketDebuggerUrl":"ws://evil.example:9331/devtools/page/3"},
              {"type":"page","url":"https://example.atlassian.net/wiki","webSocketDebuggerUrl":"ws://127.0.0.1:9331/devtools/page/4"}
            ]
            """);
        var selected = BrowserSession.FindTab(tabs.RootElement, "example.atlassian.net", 9331);
        Assert.Equal("ws://127.0.0.1:9331/devtools/page/4", selected.ToString());
    }

    [Fact]
    public void RefusesForeignOriginAndNonlocalDebugger()
    {
        using var tabs = JsonDocument.Parse("""
            [{"type":"page","url":"https://example.atlassian.net/wiki","webSocketDebuggerUrl":"ws://127.0.0.1:9332/devtools/page/1"}]
            """);
        Assert.Throws<ConfluenceException>(() => BrowserSession.FindTab(tabs.RootElement, "example.atlassian.net", 9331));
        Assert.Throws<ConfluenceException>(() => BrowserSession.FindTab(tabs.RootElement, "other.atlassian.net", 9332));
    }

    [Fact]
    public void ExpressionRechecksOriginRejectsRedirectsAndNeverReadsCookies()
    {
        var script = BrowserSession.BuildExpression("example.atlassian.net", "12345", 1024);
        Assert.Contains("location.origin !== \"https://example.atlassian.net\"", script);
        Assert.Contains("/wiki/api/v2/pages/12345?body-format=markdown", script);
        Assert.Contains("method:'GET'", script);
        Assert.Contains("redirect:'error'", script);
        Assert.DoesNotContain("document.cookie", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Network.getCookies", script, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("123/../../other")]
    [InlineData("1?other=2")]
    public async Task RefusesAnyNonNumericPathInputBeforeConnecting(string id)
    {
        using var browser = new BrowserSession("example.atlassian.net", 1, 1024);
        await Assert.ThrowsAsync<ArgumentException>(() => browser.GetPageAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task UsesLocalCdpAndRunsOnlyTheExpectedGetExpression()
    {
        using var portReservation = new TcpListener(IPAddress.Loopback, 0);
        portReservation.Start();
        var port = ((IPEndPoint)portReservation.LocalEndpoint).Port;
        portReservation.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var fakeBrowser = Task.Run(async () =>
        {
            var list = await listener.GetContextAsync().WaitAsync(timeout.Token);
            Assert.Equal("/json/list", list.Request.Url!.AbsolutePath);
            var tabs = JsonSerializer.SerializeToUtf8Bytes(new[]
            {
                new { type = "page", url = "https://example.atlassian.net/wiki",
                    webSocketDebuggerUrl = $"ws://127.0.0.1:{port}/devtools/page/test" }
            });
            await list.Response.OutputStream.WriteAsync(tabs, timeout.Token);
            list.Response.Close();
            var connection = await listener.GetContextAsync().WaitAsync(timeout.Token);
            var webSocket = (await connection.AcceptWebSocketAsync(null)).WebSocket;
            using (webSocket)
            {
                var buffer = new byte[16384];
                var received = await webSocket.ReceiveAsync(buffer, timeout.Token);
                using var command = JsonDocument.Parse(buffer.AsMemory(0, received.Count));
                Assert.Equal("Runtime.evaluate", command.RootElement.GetProperty("method").GetString());
                var expression = command.RootElement.GetProperty("params").GetProperty("expression").GetString()!;
                Assert.Contains("redirect:'error'", expression);
                Assert.DoesNotContain("document.cookie", expression, StringComparison.OrdinalIgnoreCase);
                var envelope = JsonSerializer.Serialize(new { status = 200, contentType = "application/json", body = "{}" });
                var response = JsonSerializer.SerializeToUtf8Bytes(new { id = 1, result = new { result = new { value = envelope } } });
                await webSocket.SendAsync(response, WebSocketMessageType.Text, true, timeout.Token);
            }
        }, timeout.Token);

        using var browser = new BrowserSession("example.atlassian.net", port, 4096);
        var response = await browser.GetPageAsync("12345", timeout.Token);
        Assert.Equal(200, response.Status);
        Assert.Equal("{}", response.Body);
        await fakeBrowser;
    }

    [Fact]
    public async Task BrowserExpressionDoesNotFollowRedirects()
    {
        const string harness = """
            const http = require('node:http');
            let redirected = false;
            const server = http.createServer((request, response) => {
              if (request.url === '/redirect-target') { redirected = true; response.end('unexpected'); return; }
              response.writeHead(302, {location:'/redirect-target'}); response.end();
            });
            server.listen(0, '127.0.0.1', async () => {
              const base = `http://127.0.0.1:${server.address().port}`;
              const nativeFetch = fetch;
              globalThis.location = {origin:'https://example.atlassian.net'};
              globalThis.fetch = (path, options) => nativeFetch(base + path, options);
              let failed = false;
              try { await eval(process.env.EXPRESSION); } catch { failed = true; }
              server.close(() => { process.exitCode = failed && !redirected ? 0 : 1; });
            });
            """;
        var start = new ProcessStartInfo("node") { UseShellExecute = false, RedirectStandardError = true };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add(harness);
        start.Environment["EXPRESSION"] = BrowserSession.BuildExpression("example.atlassian.net", "12345", 1024);
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await process.WaitForExitAsync(timeout.Token);
        Assert.Equal(0, process.ExitCode);
    }
}
