using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using AtlassianConfluence;

namespace AtlassianConfluence.Tests;

public sealed class McpEndpointTests
{
    [Fact]
    public async Task EndpointRejectsMissingAndIncorrectKeys()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(typeof(ApiKeyMiddleware).Assembly.Location);
        start.Environment["CONFLUENCE_MCP_KEY"] = "local-test-key";
        start.Environment["CONFLUENCE_MCP_PORT"] = port.ToString();
        using var process = Process.Start(start)!;
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };

        try
        {
            HttpResponseMessage? response = null;
            for (var attempt = 0; attempt < 50; attempt++)
            {
                try
                {
                    response = await client.GetAsync("mcp");
                    break;
                }
                catch (HttpRequestException) when (!process.HasExited)
                {
                    await Task.Delay(100);
                }
            }
            Assert.NotNull(response);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            response.Dispose();

            client.DefaultRequestHeaders.Add("X-Api-Key", "wrong-key");
            using var wrong = await client.GetAsync("mcp");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

            client.DefaultRequestHeaders.Remove("X-Api-Key");
            client.DefaultRequestHeaders.Add("X-Api-Key", "local-test-key");
            using var authorized = await client.GetAsync("mcp");
            Assert.NotEqual(HttpStatusCode.Unauthorized, authorized.StatusCode);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }
}
