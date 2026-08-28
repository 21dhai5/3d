using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FormaAI.Mcp;
using ModelContextProtocol;

namespace FormaAI.McpServer;

public sealed class ScenePipeClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string pipeName = FormaMcpProtocol.GetPipeName();
    private readonly string source = GetSource();

    public async Task<string> InvokeAsync<TArguments>(
        string tool,
        TArguments arguments,
        CancellationToken cancellationToken)
    {
        var request = new ScenePipeRequest
        {
            Tool = tool,
            Source = source,
            Arguments = JsonSerializer.SerializeToElement(arguments, JsonOptions),
        };

        try
        {
            // A fresh connection per call keeps the bridge stateless and lets multiple MCP hosts share one app.
            await using var pipe = new NamedPipeClientStream(
                ".",
                pipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(5000, cancellationToken);

            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
            {
                AutoFlush = true,
            };
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);

            var requestJson = JsonSerializer.Serialize(request, JsonOptions);
            await writer.WriteLineAsync(requestJson.AsMemory(), cancellationToken);
            var responseJson = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(responseJson))
            {
                throw new McpException("Forma AI 没有返回工具执行结果。");
            }

            var response = JsonSerializer.Deserialize<ScenePipeResponse>(responseJson, JsonOptions)
                ?? throw new McpException("Forma AI 返回了无效的工具执行结果。");
            if (!response.Success)
            {
                throw new McpException(response.Error ?? "Forma AI 拒绝了工具调用。");
            }

            return response.Message;
        }
        catch (McpException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException)
        {
            throw new McpException(
                "无法连接 Forma AI 桌面应用。请先启动 FormaAI.exe，并保持模型窗口打开。",
                exception);
        }
    }

    private static string GetSource()
    {
        var configured = Environment.GetEnvironmentVariable(FormaMcpProtocol.SourceEnvironmentVariable)?.Trim();
        return string.IsNullOrWhiteSpace(configured) || configured.Length > 64 ? "codex" : configured;
    }
}
