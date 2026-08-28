using System.Text.RegularExpressions;
using FormaAI.Models;

namespace FormaAI.Services;

public sealed partial class SceneToolGateway
{
    private const int MaximumPartCount = 300;

    private static readonly HashSet<string> SupportedPrimitives =
    [
        "box",
        "sphere",
        "cylinder",
        "cone",
        "torus",
    ];

    public ToolExecutionResult ExecuteBatch(SceneDocument source, IReadOnlyList<ToolCommand> commands)
    {
        if (commands.Count == 0)
        {
            return new ToolExecutionResult { Error = "AI 没有返回可执行的场景命令。" };
        }

        var scene = source.Clone();
        var activities = new List<string>(commands.Count);

        try
        {
            // Execute against a clone so a rejected AI command cannot partially mutate the live scene.
            foreach (var command in commands)
            {
                activities.Add(Execute(scene, command));
            }

            ValidateScene(scene);
            return new ToolExecutionResult { Scene = scene, Activities = activities };
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return new ToolExecutionResult { Error = exception.Message };
        }
    }

    public void ValidateScene(SceneDocument scene)
    {
        if (scene.Parts.Count > MaximumPartCount)
        {
            throw new InvalidOperationException($"场景最多支持 {MaximumPartCount} 个部件。");
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in scene.Parts)
        {
            ValidatePart(part);
            if (!ids.Add(part.Id))
            {
                throw new InvalidOperationException($"部件 ID 重复：{part.Id}");
            }
        }
    }

    private static string Execute(SceneDocument scene, ToolCommand command)
    {
        return command.Tool.Trim().ToLowerInvariant() switch
        {
            "scene.replace_template" => ReplaceTemplate(scene, command),
            "scene.clear" => ClearScene(scene),
            "scene.update" => UpdateScene(scene, command),
            "model.add" => AddPart(scene, command),
            "model.update" => UpdateParts(scene, command),
            "model.remove" => RemoveParts(scene, command),
            "material.apply" => ApplyMaterial(scene, command),
            _ => throw new InvalidOperationException($"不允许的工具：{command.Tool}"),
        };
    }

    private static string ReplaceTemplate(SceneDocument scene, ToolCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Template))
        {
            throw new InvalidOperationException("预置模型命令缺少 template。");
        }

        scene.Parts = SceneTemplates.CreateParts(command.Template);
        scene.Name = command.Name?.Trim() ?? command.Template.ToLowerInvariant() switch
        {
            "chair" => "弧线休闲椅",
            "table" => "轻量工作桌",
            "lamp" => "工作台灯",
            "robot" => "桌面机器人",
            _ => "AI 场景",
        };
        return $"已生成{scene.Name}";
    }

    private static string ClearScene(SceneDocument scene)
    {
        scene.Parts.Clear();
        scene.Name = "未命名场景";
        return "已清空场景";
    }

    private static string UpdateScene(SceneDocument scene, ToolCommand command)
    {
        if (!string.IsNullOrWhiteSpace(command.Name))
        {
            scene.Name = command.Name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(command.Background))
        {
            var background = command.Background.Trim().ToLowerInvariant();
            if (background is not ("studio" or "light" or "dark"))
            {
                throw new InvalidOperationException($"不支持的场景背景：{background}");
            }

            scene.Background = background;
        }

        if (command.ShowGrid is not null)
        {
            scene.ShowGrid = command.ShowGrid.Value;
        }

        return "已更新场景";
    }

    private static string AddPart(SceneDocument scene, ToolCommand command)
    {
        var id = string.IsNullOrWhiteSpace(command.Id)
            ? $"part-{Guid.NewGuid():N}"[..13]
            : command.Id.Trim();

        if (scene.Parts.Any(part => part.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"部件 ID 已存在：{id}");
        }

        var part = new ScenePart
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(command.Name) ? "AI 部件" : command.Name.Trim(),
            Primitive = string.IsNullOrWhiteSpace(command.Primitive) ? "box" : command.Primitive.Trim().ToLowerInvariant(),
            Position = command.Position?.Clone() ?? new Vector3Value(),
            Rotation = command.Rotation?.Clone() ?? new Vector3Value(),
            Scale = command.Scale?.Clone() ?? Vector3Value.One(),
            Visible = command.Visible ?? true,
            Material = new SceneMaterial
            {
                Color = command.Color ?? "#D86C5B",
                Metalness = command.Metalness ?? 0.1,
                Roughness = command.Roughness ?? 0.62,
            },
        };

        ValidatePart(part);
        scene.Parts.Add(part);
        return $"已添加{part.Name}";
    }

    private static string UpdateParts(SceneDocument scene, ToolCommand command)
    {
        var targets = ResolveTargets(scene, command.Target);
        foreach (var part in targets)
        {
            if (!string.IsNullOrWhiteSpace(command.Name) && targets.Count == 1)
            {
                part.Name = command.Name.Trim();
            }

            if (!string.IsNullOrWhiteSpace(command.Primitive))
            {
                part.Primitive = command.Primitive.Trim().ToLowerInvariant();
            }

            ApplyVector(part.Position, command.Position, command.PositionDelta, null);
            ApplyVector(part.Rotation, command.Rotation, command.RotationDelta, null);
            ApplyVector(part.Scale, command.Scale, null, command.ScaleMultiplier);

            if (command.Visible is not null)
            {
                part.Visible = command.Visible.Value;
            }

            ValidatePart(part);
        }

        return targets.Count == 1 ? $"已调整{targets[0].Name}" : $"已调整 {targets.Count} 个部件";
    }

    private static string RemoveParts(SceneDocument scene, ToolCommand command)
    {
        var targets = ResolveTargets(scene, command.Target);
        foreach (var part in targets)
        {
            scene.Parts.Remove(part);
        }

        return targets.Count == 1 ? $"已删除{targets[0].Name}" : $"已删除 {targets.Count} 个部件";
    }

    private static string ApplyMaterial(SceneDocument scene, ToolCommand command)
    {
        var targets = ResolveTargets(scene, command.Target);
        foreach (var part in targets)
        {
            if (!string.IsNullOrWhiteSpace(command.Color))
            {
                part.Material.Color = command.Color.Trim().ToUpperInvariant();
            }

            if (command.Metalness is not null)
            {
                part.Material.Metalness = command.Metalness.Value;
            }

            if (command.Roughness is not null)
            {
                part.Material.Roughness = command.Roughness.Value;
            }

            ValidateMaterial(part.Material);
        }

        return targets.Count == 1 ? $"已更新{targets[0].Name}材质" : $"已更新 {targets.Count} 个部件的材质";
    }

    private static List<ScenePart> ResolveTargets(SceneDocument scene, string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            throw new InvalidOperationException("工具命令缺少 target。");
        }

        if (target == "*")
        {
            if (scene.Parts.Count == 0)
            {
                throw new InvalidOperationException("当前场景没有可编辑的部件。");
            }

            return [.. scene.Parts];
        }

        var part = scene.Parts.FirstOrDefault(item => item.Id.Equals(target, StringComparison.OrdinalIgnoreCase));
        return part is null
            ? throw new InvalidOperationException($"找不到部件：{target}")
            : [part];
    }

    private static void ApplyVector(
        Vector3Value destination,
        Vector3Value? absolute,
        Vector3Value? delta,
        Vector3Value? multiplier)
    {
        if (absolute is not null)
        {
            destination.X = absolute.X;
            destination.Y = absolute.Y;
            destination.Z = absolute.Z;
        }

        if (delta is not null)
        {
            destination.X += delta.X;
            destination.Y += delta.Y;
            destination.Z += delta.Z;
        }

        if (multiplier is not null)
        {
            destination.X *= multiplier.X;
            destination.Y *= multiplier.Y;
            destination.Z *= multiplier.Z;
        }
    }

    private static void ValidatePart(ScenePart part)
    {
        if (!IdPattern().IsMatch(part.Id))
        {
            throw new InvalidOperationException($"部件 ID 无效：{part.Id}");
        }

        if (string.IsNullOrWhiteSpace(part.Name) || part.Name.Length > 80)
        {
            throw new InvalidOperationException($"部件名称无效：{part.Name}");
        }

        if (!SupportedPrimitives.Contains(part.Primitive))
        {
            throw new InvalidOperationException($"不支持的几何体：{part.Primitive}");
        }

        ValidateFinite(part.Position, -1000, 1000, "位置");
        ValidateFinite(part.Rotation, -36000, 36000, "旋转");
        ValidateFinite(part.Scale, 0.02, 1000, "缩放");
        ValidateMaterial(part.Material);
    }

    private static void ValidateMaterial(SceneMaterial material)
    {
        if (!ColorPattern().IsMatch(material.Color))
        {
            throw new InvalidOperationException($"材质颜色无效：{material.Color}");
        }

        if (!double.IsFinite(material.Metalness) || material.Metalness is < 0 or > 1)
        {
            throw new InvalidOperationException("金属度必须在 0 到 1 之间。");
        }

        if (!double.IsFinite(material.Roughness) || material.Roughness is < 0 or > 1)
        {
            throw new InvalidOperationException("粗糙度必须在 0 到 1 之间。");
        }
    }

    private static void ValidateFinite(Vector3Value vector, double minimum, double maximum, string label)
    {
        if (!double.IsFinite(vector.X) || !double.IsFinite(vector.Y) || !double.IsFinite(vector.Z) ||
            vector.X < minimum || vector.X > maximum ||
            vector.Y < minimum || vector.Y > maximum ||
            vector.Z < minimum || vector.Z > maximum)
        {
            throw new InvalidOperationException($"{label}参数超出允许范围。");
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();
}
