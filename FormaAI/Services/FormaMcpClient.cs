using System.Text.Json;
using FormaAI.Mcp;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace FormaAI.Services;

public sealed class McpToolDefinition
{
    public required string Name { get; init; }

    public string Description { get; init; } = string.Empty;

    public required JsonElement InputSchema { get; init; }
}

public interface IFormaMcpClient
{
    IReadOnlyList<McpToolDefinition> Tools { get; }

    Task<string> CallToolAsync(string toolName, JsonElement arguments, CancellationToken cancellationToken);
}

public sealed class FormaMcpClient : IFormaMcpClient, IAsyncDisposable
{
    private readonly McpClient client;

    private FormaMcpClient(McpClient client, IReadOnlyList<McpToolDefinition> tools)
    {
        this.client = client;
        Tools = tools;
    }

    public IReadOnlyList<McpToolDefinition> Tools { get; }

    public static async Task<FormaMcpClient> CreateAsync(
        string source,
        CancellationToken cancellationToken)
    {
        var serverDirectory = Path.Combine(AppContext.BaseDirectory, "McpServer");
        var executablePath = Path.Combine(serverDirectory, "FormaAI.McpServer.exe");
        var assemblyPath = Path.Combine(serverDirectory, "FormaAI.McpServer.dll");

        string command;
        string[] arguments;
        if (File.Exists(executablePath))
        {
            command = executablePath;
            arguments = [];
        }
        else if (File.Exists(assemblyPath))
        {
            command = "dotnet";
            arguments = [assemblyPath];
        }
        else
        {
            throw new FileNotFoundException("找不到随应用发布的 Forma AI MCP Server。", serverDirectory);
        }

        // Forward only the environment needed to start .NET and address this app's private pipe.
        var environment = StdioClientTransportOptions.GetDefaultEnvironmentVariables();
        environment[FormaMcpProtocol.PipeEnvironmentVariable] = FormaMcpProtocol.GetPipeName();
        environment[FormaMcpProtocol.SourceEnvironmentVariable] = source;

        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "forma-ai",
            Command = command,
            Arguments = arguments,
            WorkingDirectory = serverDirectory,
            InheritEnvironmentVariables = false,
            EnvironmentVariables = environment,
        });

        var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        try
        {
            var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);
            var definitions = tools.Select(tool => new McpToolDefinition
            {
                Name = tool.Name,
                Description = tool.Description ?? string.Empty,
                InputSchema = tool.ProtocolTool.InputSchema.Clone(),
            }).ToList();
            return new FormaMcpClient(client, definitions);
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    public async Task<string> CallToolAsync(
        string toolName,
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        if (arguments.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("MCP 工具参数必须是 JSON 对象。");
        }

        var values = arguments.EnumerateObject().ToDictionary(
            property => property.Name,
            property => (object?)property.Value.Clone());
        var result = await client.CallToolAsync(
            toolName,
            values,
            cancellationToken: cancellationToken);
        var text = string.Join(
            "\n",
            result.Content.OfType<TextContentBlock>().Select(block => block.Text).Where(value => !string.IsNullOrWhiteSpace(value)));

        if (result.IsError == true)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(text) ? "MCP 工具执行失败。" : text);
        }

        return string.IsNullOrWhiteSpace(text) ? "工具已执行。" : text;
    }

    public ValueTask DisposeAsync() => client.DisposeAsync();
}
