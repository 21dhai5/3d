using System.ComponentModel;
using FormaAI.Mcp;
using FormaAI.Models;
using ModelContextProtocol.Server;

namespace FormaAI.McpServer.Tools;

[McpServerToolType]
public static class SceneTools
{
    [McpServerTool(
        Name = FormaMcpToolNames.SceneGet,
        Title = "读取当前场景",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false)]
    [Description("读取 Forma AI 当前显示的完整场景 JSON。编辑已有模型前必须先调用。")]
    public static Task<string> GetAsync(ScenePipeClient pipe, CancellationToken cancellationToken) =>
        pipe.InvokeAsync(FormaMcpToolNames.SceneGet, new { }, cancellationToken);

    [McpServerTool(
        Name = FormaMcpToolNames.SceneClear,
        Title = "清空场景",
        Destructive = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description("删除场景中的全部模型部件。")]
    public static Task<string> ClearAsync(ScenePipeClient pipe, CancellationToken cancellationToken)
    {
        var command = new ToolCommand { Tool = "scene.clear" };
        return pipe.InvokeAsync(FormaMcpToolNames.SceneClear, command, cancellationToken);
    }

    [McpServerTool(
        Name = FormaMcpToolNames.SceneUpdate,
        Title = "修改场景设置",
        Destructive = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description("修改场景名称、背景和网格显示。")]
    public static Task<string> UpdateAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("新的场景名称。")]
        string? name = null,
        [Description("背景：studio、light 或 dark。")]
        string? background = null,
        [Description("是否显示地面网格。")]
        bool? showGrid = null)
    {
        var command = new ToolCommand
        {
            Tool = "scene.update",
            Name = name,
            Background = background,
            ShowGrid = showGrid,
        };
        return pipe.InvokeAsync(FormaMcpToolNames.SceneUpdate, command, cancellationToken);
    }

    [McpServerTool(
        Name = FormaMcpToolNames.SceneFitView,
        Title = "完整显示模型",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false)]
    [Description("调整相机，让当前模型完整显示在窗口中。结构修改完成后调用。")]
    public static Task<string> FitViewAsync(ScenePipeClient pipe, CancellationToken cancellationToken) =>
        pipe.InvokeAsync(FormaMcpToolNames.SceneFitView, new { }, cancellationToken);
}
