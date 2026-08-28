using System.Text.Json;
using FormaAI.Mcp;
using FormaAI.Models;

namespace FormaAI.Services;

public sealed class McpInvocation
{
    public required string Tool { get; init; }

    public required JsonElement Arguments { get; init; }
}

public static class ToolCommandMcpMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static McpInvocation Map(ToolCommand command) => command.Tool switch
    {
        "scene.replace_template" => Create(FormaMcpToolNames.ModelingGenerateTemplate, new
        {
            template = command.Template,
            name = command.Name,
        }),
        "scene.clear" => Create(FormaMcpToolNames.SceneClear, new { }),
        "scene.update" => Create(FormaMcpToolNames.SceneUpdate, new
        {
            name = command.Name,
            background = command.Background,
            showGrid = command.ShowGrid,
        }),
        "model.add" => Create(FormaMcpToolNames.ModelingAddPrimitive, new
        {
            id = command.Id,
            name = command.Name,
            primitive = command.Primitive,
            position = command.Position,
            scale = command.Scale,
            rotation = command.Rotation,
            color = command.Color,
            metalness = command.Metalness,
            roughness = command.Roughness,
        }),
        "model.update" => Create(FormaMcpToolNames.ModelingUpdate, new
        {
            target = command.Target,
            name = command.Name,
            primitive = command.Primitive,
            position = command.Position,
            positionDelta = command.PositionDelta,
            rotation = command.Rotation,
            rotationDelta = command.RotationDelta,
            scale = command.Scale,
            scaleMultiplier = command.ScaleMultiplier,
            visible = command.Visible,
        }),
        "model.remove" => Create(FormaMcpToolNames.ModelingRemove, new { target = command.Target }),
        "material.apply" => Create(FormaMcpToolNames.MaterialApply, new
        {
            target = command.Target,
            color = command.Color,
            metalness = command.Metalness,
            roughness = command.Roughness,
        }),
        _ => throw new InvalidOperationException($"无法映射到 MCP 的命令：{command.Tool}"),
    };

    private static McpInvocation Create(string tool, object arguments) => new()
    {
        Tool = tool,
        Arguments = JsonSerializer.SerializeToElement(arguments, JsonOptions),
    };
}
