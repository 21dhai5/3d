using FormaAI.McpServer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

var builder = Host.CreateApplicationBuilder(args);

// STDOUT belongs exclusively to MCP JSON-RPC; all diagnostics go to STDERR.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddSingleton<ScenePipeClient>();
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation
        {
            Name = "forma-ai",
            Version = "2.0.0",
        };
        options.ServerInstructions =
            "Edit only the scene displayed by the running Forma AI Windows application. " +
            "Read scene_get before modifying existing parts. Use stable part IDs, keep geometry near the origin and above y=0, " +
            "and call scene_fit_view after structural changes. Modeling units are meter-like. " +
            "All write tools are validated by the application and support undo.";
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();

namespace FormaAI.McpServer
{
    public sealed class McpServerAssemblyMarker;
}
