using System.ComponentModel;
using FormaAI.Mcp;
using FormaAI.Models;
using ModelContextProtocol.Server;

namespace FormaAI.McpServer.Tools;

[McpServerToolType]
public static class MaterialTools
{
    [McpServerTool(
        Name = FormaMcpToolNames.MaterialApply,
        Title = "应用材质",
        Destructive = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description("修改一个或全部模型部件的颜色、金属度和粗糙度。")]
    public static Task<string> ApplyAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("部件 ID，或 * 表示全部部件。")]
        string target,
        [Description("十六进制颜色，例如 #202323。")]
        string? color = null,
        [Description("金属度，范围 0 到 1。")]
        double? metalness = null,
        [Description("粗糙度，范围 0 到 1。")]
        double? roughness = null)
    {
        var command = new ToolCommand
        {
            Tool = "material.apply",
            Target = target,
            Color = color,
            Metalness = metalness,
            Roughness = roughness,
        };
        return pipe.InvokeAsync(FormaMcpToolNames.MaterialApply, command, cancellationToken);
    }
}
