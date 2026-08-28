using System.ComponentModel;
using FormaAI.Mcp;
using FormaAI.Models;
using ModelContextProtocol.Server;

namespace FormaAI.McpServer.Tools;

[McpServerToolType]
public static class ModelingTools
{
    [McpServerTool(
        Name = FormaMcpToolNames.ModelingBuildScene,
        Title = "批量构建组合模型",
        Destructive = true,
        OpenWorld = false)]
    [Description("用基础几何体清单原子构建一个完整组合模型。整批先校验再提交，适合一次生成复杂模型。")]
    public static Task<string> BuildSceneAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("模型或场景的中文名称。")]
        string name,
        [Description("完整部件清单。每个部件需要稳定且唯一的 ID，并明确几何、位置、尺寸和材质。")]
        List<PrimitivePartSpec> parts,
        [Description("是否先替换当前场景。生成新模型时使用 true；向现有模型补充部件时使用 false。")]
        bool replace = true)
    {
        var request = new ModelBuildRequest { Name = name, Parts = parts, Replace = replace };
        return pipe.InvokeAsync(FormaMcpToolNames.ModelingBuildScene, request, cancellationToken);
    }

    [McpServerTool(
        Name = FormaMcpToolNames.ModelingGenerateTemplate,
        Title = "生成组合模型",
        Destructive = true,
        OpenWorld = false)]
    [Description("用内置模板替换当前场景。适合快速生成椅子、桌子、台灯或机器人。")]
    public static Task<string> GenerateTemplateAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("模板代码：chair、table、lamp 或 robot。")]
        string template,
        [Description("可选的中文场景名称。")]
        string? name = null)
    {
        var command = new ToolCommand
        {
            Tool = "scene.replace_template",
            Template = template,
            Name = name,
        };
        return pipe.InvokeAsync(FormaMcpToolNames.ModelingGenerateTemplate, command, cancellationToken);
    }

    [McpServerTool(
        Name = FormaMcpToolNames.ModelingAddPrimitive,
        Title = "添加几何部件",
        Destructive = false,
        OpenWorld = false)]
    [Description("向当前模型添加一个基础几何部件。复杂模型应拆成多个带稳定 ID 的部件。")]
    public static Task<string> AddPrimitiveAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("唯一部件 ID，只能包含字母、数字、下划线和连字符。")]
        string id,
        [Description("用户可读的部件名称。")]
        string name,
        [Description("几何类型：box、sphere、cylinder、cone 或 torus。")]
        string primitive,
        [Description("部件中心位置。Y 轴向上。")]
        Vector3Value? position = null,
        [Description("部件尺寸缩放，所有分量必须大于 0。")]
        Vector3Value? scale = null,
        [Description("欧拉旋转角度，单位为度。")]
        Vector3Value? rotation = null,
        [Description("十六进制颜色，例如 #D86C5B。")]
        string? color = null,
        [Description("金属度，范围 0 到 1。")]
        double? metalness = null,
        [Description("粗糙度，范围 0 到 1。")]
        double? roughness = null)
    {
        var command = new ToolCommand
        {
            Tool = "model.add",
            Id = id,
            Name = name,
            Primitive = primitive,
            Position = position,
            Scale = scale,
            Rotation = rotation,
            Color = color,
            Metalness = metalness,
            Roughness = roughness,
        };
        return pipe.InvokeAsync(FormaMcpToolNames.ModelingAddPrimitive, command, cancellationToken);
    }

    [McpServerTool(
        Name = FormaMcpToolNames.ModelingUpdate,
        Title = "修改模型部件",
        Destructive = true,
        OpenWorld = false)]
    [Description("修改一个部件或用 * 修改全部部件的位置、旋转、尺寸、名称、几何类型或可见性。")]
    public static Task<string> UpdateAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("部件 ID，或 * 表示全部部件。")]
        string target,
        [Description("仅单个部件可设置的新名称。")]
        string? name = null,
        [Description("新的几何类型。")]
        string? primitive = null,
        [Description("绝对位置。")]
        Vector3Value? position = null,
        [Description("相对位置增量。")]
        Vector3Value? positionDelta = null,
        [Description("绝对旋转角度。")]
        Vector3Value? rotation = null,
        [Description("相对旋转角度增量。")]
        Vector3Value? rotationDelta = null,
        [Description("绝对尺寸缩放。")]
        Vector3Value? scale = null,
        [Description("当前尺寸的乘数。")]
        Vector3Value? scaleMultiplier = null,
        [Description("是否显示部件。")]
        bool? visible = null)
    {
        var command = new ToolCommand
        {
            Tool = "model.update",
            Target = target,
            Name = name,
            Primitive = primitive,
            Position = position,
            PositionDelta = positionDelta,
            Rotation = rotation,
            RotationDelta = rotationDelta,
            Scale = scale,
            ScaleMultiplier = scaleMultiplier,
            Visible = visible,
        };
        return pipe.InvokeAsync(FormaMcpToolNames.ModelingUpdate, command, cancellationToken);
    }

    [McpServerTool(
        Name = FormaMcpToolNames.ModelingRemove,
        Title = "删除模型部件",
        Destructive = true,
        OpenWorld = false)]
    [Description("删除指定部件，或用 * 删除全部部件。")]
    public static Task<string> RemoveAsync(
        ScenePipeClient pipe,
        CancellationToken cancellationToken,
        [Description("部件 ID，或 * 表示全部部件。")]
        string target)
    {
        var command = new ToolCommand { Tool = "model.remove", Target = target };
        return pipe.InvokeAsync(FormaMcpToolNames.ModelingRemove, command, cancellationToken);
    }
}
