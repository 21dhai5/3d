using System.Text.Json.Serialization;

namespace FormaAI.Models;

public sealed class Vector3Value
{
    public double X { get; set; }

    public double Y { get; set; }

    public double Z { get; set; }

    public static Vector3Value One() => new() { X = 1, Y = 1, Z = 1 };

    public Vector3Value Clone() => new() { X = X, Y = Y, Z = Z };
}

public sealed class SceneMaterial
{
    public string Color { get; set; } = "#D86C5B";

    public double Metalness { get; set; } = 0.1;

    public double Roughness { get; set; } = 0.62;

    public SceneMaterial Clone() => new()
    {
        Color = Color,
        Metalness = Metalness,
        Roughness = Roughness,
    };
}

public sealed class ScenePart
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Primitive { get; set; } = "box";

    public Vector3Value Position { get; set; } = new();

    public Vector3Value Rotation { get; set; } = new();

    public Vector3Value Scale { get; set; } = Vector3Value.One();

    public SceneMaterial Material { get; set; } = new();

    public bool Visible { get; set; } = true;

    public ScenePart Clone() => new()
    {
        Id = Id,
        Name = Name,
        Primitive = Primitive,
        Position = Position.Clone(),
        Rotation = Rotation.Clone(),
        Scale = Scale.Clone(),
        Material = Material.Clone(),
        Visible = Visible,
    };
}

public sealed class SceneDocument
{
    public int Version { get; set; } = 1;

    public string Name { get; set; } = "未命名场景";

    public string Background { get; set; } = "studio";

    public bool ShowGrid { get; set; } = true;

    public List<ScenePart> Parts { get; set; } = [];

    public SceneDocument Clone() => new()
    {
        Version = Version,
        Name = Name,
        Background = Background,
        ShowGrid = ShowGrid,
        Parts = Parts.Select(part => part.Clone()).ToList(),
    };
}

public sealed class ToolCommand
{
    public string Tool { get; set; } = string.Empty;

    public string? Target { get; set; }

    public string? Template { get; set; }

    public string? Id { get; set; }

    public string? Name { get; set; }

    public string? Primitive { get; set; }

    public Vector3Value? Position { get; set; }

    public Vector3Value? PositionDelta { get; set; }

    public Vector3Value? Rotation { get; set; }

    public Vector3Value? RotationDelta { get; set; }

    public Vector3Value? Scale { get; set; }

    public Vector3Value? ScaleMultiplier { get; set; }

    public string? Color { get; set; }

    public double? Metalness { get; set; }

    public double? Roughness { get; set; }

    public bool? Visible { get; set; }

    public string? Background { get; set; }

    public bool? ShowGrid { get; set; }
}

public sealed class PlanningResult
{
    public string Message { get; set; } = string.Empty;

    public List<ToolCommand> Commands { get; set; } = [];
}

public sealed class ToolExecutionResult
{
    [JsonIgnore]
    public bool Success => Error is null;

    public SceneDocument? Scene { get; init; }

    public List<string> Activities { get; init; } = [];

    public string? Error { get; init; }
}
