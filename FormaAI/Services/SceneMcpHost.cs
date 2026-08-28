using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FormaAI.Mcp;
using FormaAI.Models;
using Microsoft.UI.Dispatching;

namespace FormaAI.Services;

public sealed class SceneMcpHost : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly DispatcherQueue dispatcherQueue;
    private readonly SceneWorkspace workspace;
    private readonly Func<RendererBridge?> getRenderer;
    private readonly Action<bool> requestCameraFit;
    private readonly string transactionSource;
    private readonly CancellationTokenSource cancellationSource = new();

    private Task? listenerTask;

    public SceneMcpHost(
        DispatcherQueue dispatcherQueue,
        SceneWorkspace workspace,
        Func<RendererBridge?> getRenderer,
        Action<bool> requestCameraFit,
        string transactionSource)
    {
        this.dispatcherQueue = dispatcherQueue;
        this.workspace = workspace;
        this.getRenderer = getRenderer;
        this.requestCameraFit = requestCameraFit;
        this.transactionSource = transactionSource;
    }

    public event EventHandler<string>? Failed;

    public void Start()
    {
        listenerTask ??= ListenAsync(cancellationSource.Token);
    }

    public async ValueTask DisposeAsync()
    {
        cancellationSource.Cancel();
        if (listenerTask is not null)
        {
            try
            {
                await listenerTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        cancellationSource.Dispose();
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                // CurrentUserOnly prevents another Windows account from driving the open model window.
                await using var pipe = new NamedPipeServerStream(
                    FormaMcpProtocol.GetPipeName(),
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken);
                await HandleConnectionAsync(pipe, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Failed?.Invoke(this, $"MCP 工具通道发生错误，正在恢复：{exception.Message}");
                await Task.Delay(500, cancellationToken);
            }
        }
    }

    private async Task HandleConnectionAsync(Stream pipe, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true,
        };

        ScenePipeResponse response;
        try
        {
            var requestJson = await reader.ReadLineAsync(cancellationToken);
            var request = string.IsNullOrWhiteSpace(requestJson)
                ? throw new InvalidOperationException("MCP 工具请求为空。")
                : JsonSerializer.Deserialize<ScenePipeRequest>(requestJson, JsonOptions)
                    ?? throw new InvalidOperationException("MCP 工具请求格式无效。");
            response = await DispatchToUiAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            response = new ScenePipeResponse { Success = false, Error = exception.Message };
        }

        var responseJson = JsonSerializer.Serialize(response, JsonOptions);
        await writer.WriteLineAsync(responseJson.AsMemory(), cancellationToken);
    }

    private async Task<ScenePipeResponse> DispatchToUiAsync(
        ScenePipeRequest request,
        CancellationToken cancellationToken)
    {
        var source = new TaskCompletionSource<ScenePipeResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!dispatcherQueue.TryEnqueue(() => CompleteOnUiAsync(request, source, cancellationToken)))
        {
            return new ScenePipeResponse
            {
                Id = request.Id,
                Success = false,
                Error = "Forma AI 窗口正在关闭。",
            };
        }

        return await source.Task.WaitAsync(cancellationToken);
    }

    private async void CompleteOnUiAsync(
        ScenePipeRequest request,
        TaskCompletionSource<ScenePipeResponse> source,
        CancellationToken cancellationToken)
    {
        try
        {
            var message = await ExecuteOnUiAsync(request, cancellationToken);
            source.TrySetResult(new ScenePipeResponse
            {
                Id = request.Id,
                Success = true,
                Message = message,
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            source.TrySetCanceled(cancellationToken);
        }
        catch (Exception exception)
        {
            source.TrySetResult(new ScenePipeResponse
            {
                Id = request.Id,
                Success = false,
                Error = exception.Message,
            });
        }
    }

    private async Task<string> ExecuteOnUiAsync(ScenePipeRequest request, CancellationToken cancellationToken)
    {
        if (workspace.HasActiveTransaction && request.Source != transactionSource)
        {
            throw new InvalidOperationException("应用内 AI 正在修改场景，请稍后重试外部 Codex 操作。");
        }

        if (request.Tool == FormaMcpToolNames.SceneGet)
        {
            return workspace.Serialize();
        }

        if (request.Tool == FormaMcpToolNames.SceneFitView)
        {
            var renderer = getRenderer() ?? throw new InvalidOperationException("3D 渲染器尚未就绪。");
            await renderer.FitCameraAsync();
            return "模型已完整显示。";
        }

        if (request.Tool == FormaMcpToolNames.ModelingBuildScene)
        {
            return BuildScene(request);
        }

        if (request.Tool is FormaMcpToolNames.ExportGlb or FormaMcpToolNames.ExportSceneJson)
        {
            return await ExportAsync(request, cancellationToken);
        }

        var command = request.Arguments.Deserialize<ToolCommand>(JsonOptions)
            ?? throw new InvalidOperationException("MCP 场景命令为空。");
        ValidateToolPair(request.Tool, command.Tool);

        var needsFit = command.Tool is "scene.replace_template" or "scene.clear" or "model.add" or "model.remove";
        requestCameraFit(needsFit);
        var result = workspace.Apply([command]);
        if (!result.Success)
        {
            throw new InvalidOperationException(result.Error);
        }

        return string.Join("；", result.Activities);
    }

    private string BuildScene(ScenePipeRequest request)
    {
        var build = request.Arguments.Deserialize<ModelBuildRequest>(JsonOptions)
            ?? throw new InvalidOperationException("批量建模请求为空。");
        if (build.Parts.Count == 0)
        {
            throw new InvalidOperationException("批量建模至少需要一个部件。");
        }

        var commands = new List<ToolCommand>(build.Parts.Count + 2);
        if (build.Replace)
        {
            commands.Add(new ToolCommand { Tool = "scene.clear" });
        }

        commands.Add(new ToolCommand { Tool = "scene.update", Name = build.Name });
        commands.AddRange(build.Parts.Select(part => new ToolCommand
        {
            Tool = "model.add",
            Id = part.Id,
            Name = part.Name,
            Primitive = part.Primitive,
            Position = part.Position,
            Rotation = part.Rotation,
            Scale = part.Scale,
            Color = part.Color,
            Metalness = part.Metalness,
            Roughness = part.Roughness,
        }));

        requestCameraFit(true);
        var result = workspace.Apply(commands);
        if (!result.Success)
        {
            throw new InvalidOperationException(result.Error);
        }

        return $"已原子构建{build.Name}，共 {build.Parts.Count} 个部件。";
    }

    private async Task<string> ExportAsync(ScenePipeRequest request, CancellationToken cancellationToken)
    {
        var export = request.Arguments.Deserialize<ExportRequest>(JsonOptions)
            ?? throw new InvalidOperationException("导出请求为空。");
        var expectedExtension = request.Tool == FormaMcpToolNames.ExportGlb ? ".glb" : ".json";
        var path = ValidateExportPath(export.Path, expectedExtension);
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("无法确定导出目录。");
        Directory.CreateDirectory(directory);

        if (request.Tool == FormaMcpToolNames.ExportSceneJson)
        {
            await File.WriteAllTextAsync(path, workspace.Serialize(), Encoding.UTF8, cancellationToken);
            return $"场景 JSON 已导出到 {path}";
        }

        if (workspace.Current.Parts.Count == 0)
        {
            throw new InvalidOperationException("当前场景没有可导出的模型。");
        }

        var renderer = getRenderer() ?? throw new InvalidOperationException("3D 渲染器尚未就绪。");
        await renderer.SetSceneAsync(workspace.Current, false);
        var bytes = await renderer.ExportGlbAsync(cancellationToken);
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        return $"GLB 已导出到 {path}";
    }

    private static string ValidateExportPath(string path, string expectedExtension)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException("导出工具需要绝对文件路径。");
        }

        var fullPath = Path.GetFullPath(path.Trim());
        if (!Path.GetExtension(fullPath).Equals(expectedExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"导出文件必须使用 {expectedExtension} 扩展名。");
        }

        return fullPath;
    }

    private static void ValidateToolPair(string externalTool, string internalTool)
    {
        var valid = externalTool switch
        {
            FormaMcpToolNames.ModelingGenerateTemplate => internalTool == "scene.replace_template",
            FormaMcpToolNames.ModelingAddPrimitive => internalTool == "model.add",
            FormaMcpToolNames.ModelingUpdate => internalTool == "model.update",
            FormaMcpToolNames.ModelingRemove => internalTool == "model.remove",
            FormaMcpToolNames.MaterialApply => internalTool == "material.apply",
            FormaMcpToolNames.SceneClear => internalTool == "scene.clear",
            FormaMcpToolNames.SceneUpdate => internalTool == "scene.update",
            _ => false,
        };

        if (!valid)
        {
            throw new InvalidOperationException($"不允许的 MCP 工具映射：{externalTool}");
        }
    }
}
