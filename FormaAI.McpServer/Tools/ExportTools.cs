using System.ComponentModel;
using FormaAI.Mcp;
using ModelContextProtocol.Server;

namespace FormaAI.McpServer.Tools;

[McpServerToolType]
public static class ExportTools
{
    [McpServerTool(
        Name = FormaMcpToolNames.ExportGlb,
        Title = "导出 GLB",
        Destructive = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description("把当前可见模型导出为 glTF 2.0 二进制 GLB 文件。路径必须以 .glb 结尾。")]
    public static Task<string> ExportGlbAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("目标文件的绝对路径。已有文件会被覆盖。")]
        string path) =>
        pipe.InvokeAsync(FormaMcpToolNames.ExportGlb, new ExportRequest { Path = path }, cancellationToken);

    [McpServerTool(
        Name = FormaMcpToolNames.ExportSceneJson,
        Title = "导出场景 JSON",
        Destructive = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description("把当前可编辑场景导出为 Forma AI JSON 文件。路径必须以 .json 结尾。")]
    public static Task<string> ExportSceneJsonAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("目标文件的绝对路径。已有文件会被覆盖。")]
        string path) =>
        pipe.InvokeAsync(FormaMcpToolNames.ExportSceneJson, new ExportRequest { Path = path }, cancellationToken);
}
