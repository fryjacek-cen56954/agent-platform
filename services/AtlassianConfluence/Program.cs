using AtlassianConfluence;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Warning);

var apiKey = builder.Configuration["CONFLUENCE_MCP_KEY"];
if (string.IsNullOrWhiteSpace(apiKey))
{
    throw new InvalidOperationException("Chybí CONFLUENCE_MCP_KEY; server se nespustí.");
}

var portValue = builder.Configuration["CONFLUENCE_MCP_PORT"] ?? "5280";
if (!int.TryParse(portValue, out var port) || port is < 1 or > 65535)
{
    throw new InvalidOperationException("CONFLUENCE_MCP_PORT musí být platný port.");
}

builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(port));
builder.Services.AddMcpServer().WithHttpTransport().WithTools<ConfluenceTools>();
var limits = new ConfluenceLimits(
    builder.Configuration.GetValue("CONFLUENCE_TIMEOUT_SECONDS", 30),
    builder.Configuration.GetValue("CONFLUENCE_MAX_RESPONSE_BYTES", 5_000_000),
    builder.Configuration.GetValue("CONFLUENCE_MAX_OUTPUT_BYTES", 1_000_000));
limits.Validate();
builder.Services.AddSingleton<IBrowserSession>(_ => new BrowserSession(
    builder.Configuration["CONFLUENCE_HOST"] ?? throw new InvalidOperationException("Chybí CONFLUENCE_HOST."),
    builder.Configuration.GetValue("CONFLUENCE_DEBUG_PORT", 9331),
    limits.MaxResponseBytes));
builder.Services.AddSingleton(sp => new ConfluenceClient(
    sp.GetRequiredService<IBrowserSession>(),
    builder.Configuration["CONFLUENCE_HOST"] ?? throw new InvalidOperationException("Chybí CONFLUENCE_HOST."),
    limits));
builder.Services.AddSingleton(sp => new MarkdownExport(
    sp.GetRequiredService<ConfluenceClient>(), builder.Configuration["CONFLUENCE_DEFAULT_FILE_PATH"]));

var app = builder.Build();
app.UseMiddleware<ApiKeyMiddleware>(apiKey);
app.MapMcp("/mcp");
await app.RunAsync();
