using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AtlassianConfluence.Tests;

public sealed class AspireIntegrationTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task AspireHostsMcpAgainstFakeCdpWithoutLeakingSensitiveValues()
    {
        const string key = "synthetic-mcp-key-sentinel";
        const string content = "synthetic-page-content-sentinel";
        var root = Path.GetFullPath("../../../../../", AppContext.BaseDirectory);
        var outputDirectory = Path.Combine(Path.GetTempPath(), "confluence-aspire-test-" + Guid.NewGuid().ToString("N"));
        var hostDirectory = Path.Combine(outputDirectory, "apphosts", "AgentPlatform.AppHost");
        var testHost = Path.Combine(hostDirectory, "apphost.cs");
        Directory.CreateDirectory(hostDirectory);
        File.Copy(Path.Combine(root, "apphosts", "AgentPlatform.AppHost", "apphost.cs"), testHost);
        Directory.CreateSymbolicLink(Path.Combine(outputDirectory, "apphosts", "extensions"), Path.Combine(root, "apphosts", "extensions"));
        Directory.CreateSymbolicLink(Path.Combine(outputDirectory, "services"), Path.Combine(root, "services"));
        Directory.CreateDirectory(outputDirectory);
        using var cdp = new FakeCdp(content);
        int? appHostPid = null;
        try
        {
            var environment = new Dictionary<string, string>
            {
                ["Parameters__atlassian-confluence-mcp-key"] = key,
                ["CONFLUENCE_DEBUG_PORT"] = cdp.Port.ToString(),
                ["CONFLUENCE_HOST"] = "example.atlassian.net"
            };
            var launch = await AspireAsync(hostDirectory, environment, "run", "--apphost", testHost,
                "--detach", "--isolated", "--format", "json", "--non-interactive", "--nologo");
            Assert.True(launch.ExitCode == 0, $"Aspire start failed ({launch.ExitCode}): {launch.Error}");
            using (var started = JsonDocument.Parse(launch.Output))
                appHostPid = started.RootElement.GetProperty("appHostPid").GetInt32();

            var wait = await AspireAsync(hostDirectory, null, "wait", "atlassian-confluence", "--apphost", testHost,
                "--status", "up", "--timeout", "90", "--non-interactive", "--nologo");
            Assert.Equal(0, wait.ExitCode);
            var describe = await AspireAsync(hostDirectory, null, "describe", "atlassian-confluence", "--apphost", testHost,
                "--format", "json", "--non-interactive", "--nologo");
            Assert.Equal(0, describe.ExitCode);
            Assert.DoesNotContain(key, describe.Output);
            using var description = JsonDocument.Parse(describe.Output);
            var resource = description.RootElement.GetProperty("resources")[0];
            var url = resource.GetProperty("urls")[0].GetProperty("url").GetString()!;
            Assert.Equal(JsonValueKind.Null, resource.GetProperty("environment").GetProperty("CONFLUENCE_MCP_KEY").ValueKind);

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            HttpResponseMessage? unauthorizedResponse = null;
            for (var attempt = 0; attempt < 100; attempt++)
            {
                try { unauthorizedResponse = await client.GetAsync(url); break; }
                catch (HttpRequestException) { await Task.Delay(200); }
            }
            if (unauthorizedResponse is null)
            {
                var startupLogs = await AspireAsync(hostDirectory, null, "logs", "atlassian-confluence", "--apphost", testHost,
                    "--format", "json", "--non-interactive", "--nologo");
                var sanitized = startupLogs.Output.Replace(key, "[redacted]", StringComparison.Ordinal)
                    .Replace(content, "[redacted]", StringComparison.Ordinal);
                sanitized = Regex.Replace(sanitized, @"(?i)(key|token|password)[=:]\S+", "$1=[redacted]");
                Assert.Fail("Resource nebyla dostupná. " + sanitized);
            }
            using var unauthorized = unauthorizedResponse;
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
            client.DefaultRequestHeaders.Add("Accept", "application/json, text/event-stream");

            using var initialize = await PostAsync(client, url, """
                {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"synthetic-test","version":"1"}}}
                """);
            Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
            if (initialize.Headers.TryGetValues("Mcp-Session-Id", out var sessions))
                client.DefaultRequestHeaders.Add("Mcp-Session-Id", sessions.Single());
            using var initialized = await PostAsync(client, url, """
                {"jsonrpc":"2.0","method":"notifications/initialized"}
                """);
            Assert.True(initialized.IsSuccessStatusCode);

            var target = Path.Combine(outputDirectory, "page.md");
            var request = JsonSerializer.Serialize(new
            {
                jsonrpc = "2.0", id = 2, method = "tools/call",
                @params = new { name = "confluence_get_page", arguments = new { page = "12345", save = true, path = target } }
            });
            using var saved = await PostAsync(client, url, request);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            var savedText = await saved.Content.ReadAsStringAsync();
            Assert.Contains(content, savedText);
            Assert.Contains("created", savedText);
            Assert.Equal("# " + content, await File.ReadAllTextAsync(target));

            using var byUrl = await PostAsync(client, url, """
                {"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"confluence_get_page","arguments":{"page":"https://example.atlassian.net/wiki/spaces/X/pages/12345/Test"}}}
                """);
            Assert.Contains(content, await byUrl.Content.ReadAsStringAsync());

            using var missing = await PostAsync(client, url, """
                {"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"confluence_get_page","arguments":{"page":"999"}}}
                """);
            var missingText = await missing.Content.ReadAsStringAsync();
            Assert.Contains("not_found", missingText);
            Assert.DoesNotContain("synthetic-error-body-sentinel", missingText);

            var logs = await AspireAsync(hostDirectory, null, "logs", "atlassian-confluence", "--apphost", testHost,
                "--format", "json", "--non-interactive", "--nologo");
            Assert.Equal(0, logs.ExitCode);
            Assert.DoesNotContain(key, logs.Output);
            Assert.DoesNotContain(content, logs.Output);
            Assert.DoesNotContain("synthetic-error-body-sentinel", logs.Output);
        }
        finally
        {
            if (appHostPid is not null)
            {
                var stopped = await AspireAsync(hostDirectory, null, "stop", "--pid", appHostPid.Value.ToString(), "--non-interactive", "--nologo");
                Assert.Equal(0, stopped.ExitCode);
            }
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string json) =>
        client.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task<(int ExitCode, string Output, string Error)> AspireAsync(
        string workdir, Dictionary<string, string>? environment, params string[] arguments)
    {
        var start = new ProcessStartInfo("aspire")
        {
            WorkingDirectory = workdir, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        if (environment is not null)
            foreach (var (name, value) in environment) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw; }
        var diagnostic = await error;
        diagnostic = Regex.Replace(diagnostic, @"https?://\S+", "[url redacted]");
        diagnostic = Regex.Replace(diagnostic, @"(?i)(key|token|password)[=:]\S+", "$1=[redacted]");
        diagnostic = diagnostic.Replace("synthetic-mcp-key-sentinel", "[redacted]", StringComparison.Ordinal);
        return (process.ExitCode, await output, diagnostic);
    }

    private sealed class FakeCdp : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly string _content;
        public int Port { get; }

        public FakeCdp(string content)
        {
            _content = content;
            using var reservation = new TcpListener(IPAddress.Loopback, 0);
            reservation.Start();
            Port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            reservation.Stop();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Start();
            _loop = RunAsync();
        }

        private async Task RunAsync()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var context = await _listener.GetContextAsync().WaitAsync(_stop.Token);
                    if (context.Request.Url!.AbsolutePath == "/json/list")
                    {
                        var tabs = JsonSerializer.SerializeToUtf8Bytes(new[]
                        {
                            new { type = "page", url = "https://example.atlassian.net/wiki", webSocketDebuggerUrl = $"ws://127.0.0.1:{Port}/devtools/page/test" }
                        });
                        await context.Response.OutputStream.WriteAsync(tabs, _stop.Token);
                        context.Response.Close();
                    }
                    else if (context.Request.IsWebSocketRequest)
                    {
                        using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
                        var buffer = new byte[16384];
                        var received = await socket.ReceiveAsync(buffer, _stop.Token);
                        using var command = JsonDocument.Parse(buffer.AsMemory(0, received.Count));
                        var expression = command.RootElement.GetProperty("params").GetProperty("expression").GetString()!;
                        var missing = expression.Contains("/pages/999?", StringComparison.Ordinal);
                        var page = JsonSerializer.Serialize(new
                        {
                            id = "12345", title = "Synthetic page", version = new { number = 2, createdAt = "2026-01-02T03:04:05Z" },
                            _links = new { webui = "/spaces/X/pages/12345/Test" },
                            body = new { markdown = new { representation = "markdown", value = "# " + _content } }
                        });
                        var envelope = JsonSerializer.Serialize(new
                        {
                            status = missing ? 404 : 200, contentType = "application/json",
                            body = missing ? "synthetic-error-body-sentinel" : page
                        });
                        var response = JsonSerializer.SerializeToUtf8Bytes(new { id = 1, result = new { result = new { value = envelope } } });
                        await socket.SendAsync(response, WebSocketMessageType.Text, true, _stop.Token);
                    }
                    else { context.Response.StatusCode = 404; context.Response.Close(); }
                }
            }
            catch (Exception exception) when (_stop.IsCancellationRequested && exception is OperationCanceledException or HttpListenerException or ObjectDisposedException) { }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Close();
            _loop.GetAwaiter().GetResult();
            _stop.Dispose();
        }
    }
}
