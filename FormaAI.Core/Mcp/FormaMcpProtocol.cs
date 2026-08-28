using System.Text.Json;

namespace FormaAI.Mcp;

public static class FormaMcpProtocol
{
    public const string PipeEnvironmentVariable = "FORMA_AI_PIPE_NAME";
    public const string SourceEnvironmentVariable = "FORMA_AI_MCP_SOURCE";
    public const string DefaultPipeName = "FormaAI.Scene.v1";

    public static string GetPipeName()
    {
        var configured = Environment.GetEnvironmentVariable(PipeEnvironmentVariable)?.Trim();
        if (string.IsNullOrEmpty(configured))
        {
            return DefaultPipeName;
        }

        if (configured.Length > 120 || configured.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_'))
        {
            throw new InvalidOperationException($"{PipeEnvironmentVariable} 包含无效字符。");
        }

        return configured;
    }
}

public static class FormaMcpToolNames
{
    public const string ModelingGenerateTemplate = "modeling_generate_template";
    public const string ModelingBuildScene = "modeling_build_scene";
    public const string ModelingAddPrimitive = "modeling_add_primitive";
    public const string ModelingUpdate = "modeling_update";
    public const string ModelingRemove = "modeling_remove";
    public const string MaterialApply = "material_apply";
    public const string SceneGet = "scene_get";
    public const string SceneClear = "scene_clear";
    public const string SceneUpdate = "scene_update";
    public const string SceneFitView = "scene_fit_view";
    public const string ExportGlb = "export_glb";
    public const string ExportSceneJson = "export_scene_json";
}

public sealed class ScenePipeRequest
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Tool { get; init; } = string.Empty;

    public string Source { get; init; } = "codex";

    public JsonElement Arguments { get; init; } = JsonSerializer.SerializeToElement(new { });
}

public sealed class ScenePipeResponse
{
    public string Id { get; init; } = string.Empty;

    public bool Success { get; init; }

    public string Message { get; init; } = string.Empty;

    public string? Error { get; init; }
}

public sealed class ExportRequest
{
    public string Path { get; init; } = string.Empty;
}

public sealed class ModelBuildRequest
{
    public string Name { get; init; } = "AI 模型";

    public bool Replace { get; init; } = true;

    public List<PrimitivePartSpec> Parts { get; init; } = [];
}

public sealed class PrimitivePartSpec
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Primitive { get; init; } = "box";

    public Models.Vector3Value Position { get; init; } = new();

    public Models.Vector3Value Rotation { get; init; } = new();

    public Models.Vector3Value Scale { get; init; } = Models.Vector3Value.One();

    public string Color { get; init; } = "#D86C5B";

    public double Metalness { get; init; } = 0.1;

    public double Roughness { get; init; } = 0.62;
}
