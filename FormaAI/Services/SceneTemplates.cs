using FormaAI.Models;

namespace FormaAI.Services;

public static class SceneTemplates
{
    public static SceneDocument CreateStarterScene() => new()
    {
        Name = "弧线休闲椅",
        Parts = CreateParts("chair"),
    };

    public static List<ScenePart> CreateParts(string template) => template.ToLowerInvariant() switch
    {
        "chair" => CreateChair(),
        "table" => CreateTable(),
        "lamp" => CreateLamp(),
        "robot" => CreateRobot(),
        _ => throw new InvalidOperationException($"不支持的预置模型：{template}"),
    };

    private static List<ScenePart> CreateChair()
    {
        const string upholstery = "#D86C5B";
        const string frame = "#24413E";

        return
        [
            Part("seat", "坐垫", "box", 0, 2, 0, 3.4, 0.42, 3.1, upholstery, 0.05, 0.72),
            Part("back", "靠背", "box", 0, 3.65, 1.34, 3.4, 2.9, 0.38, upholstery, 0.05, 0.72, -8, 0, 0),
            Part("leg-fl", "左前椅腿", "cylinder", -1.3, 0.95, -1.1, 0.34, 1.9, 0.34, frame, 0.62, 0.28),
            Part("leg-fr", "右前椅腿", "cylinder", 1.3, 0.95, -1.1, 0.34, 1.9, 0.34, frame, 0.62, 0.28),
            Part("leg-bl", "左后椅腿", "cylinder", -1.3, 0.95, 1.1, 0.34, 1.9, 0.34, frame, 0.62, 0.28),
            Part("leg-br", "右后椅腿", "cylinder", 1.3, 0.95, 1.1, 0.34, 1.9, 0.34, frame, 0.62, 0.28),
        ];
    }

    private static List<ScenePart> CreateTable()
    {
        const string top = "#B76E4B";
        const string frame = "#2E3A3A";

        return
        [
            Part("top", "桌面", "box", 0, 3.2, 0, 7.2, 0.38, 4.2, top, 0.05, 0.78),
            Part("leg-fl", "左前桌腿", "box", -3, 1.5, -1.5, 0.42, 3, 0.42, frame, 0.7, 0.24),
            Part("leg-fr", "右前桌腿", "box", 3, 1.5, -1.5, 0.42, 3, 0.42, frame, 0.7, 0.24),
            Part("leg-bl", "左后桌腿", "box", -3, 1.5, 1.5, 0.42, 3, 0.42, frame, 0.7, 0.24),
            Part("leg-br", "右后桌腿", "box", 3, 1.5, 1.5, 0.42, 3, 0.42, frame, 0.7, 0.24),
        ];
    }

    private static List<ScenePart> CreateLamp()
    {
        const string metal = "#315E5A";
        const string shade = "#E2B449";

        return
        [
            Part("base", "灯座", "cylinder", 0, 0.3, 0, 3.4, 0.6, 3.4, metal, 0.78, 0.2),
            Part("stem", "灯杆", "cylinder", 0, 3.2, 0, 0.38, 5.8, 0.38, metal, 0.82, 0.18),
            Part("joint", "灯头连接件", "sphere", 0, 6.15, 0, 0.7, 0.7, 0.7, metal, 0.82, 0.18),
            Part("shade", "灯罩", "cone", 0, 6.65, 0, 3.8, 2.6, 3.8, shade, 0.08, 0.52, 180, 0, 0),
        ];
    }

    private static List<ScenePart> CreateRobot()
    {
        const string shell = "#D8D5CD";
        const string joint = "#2A514D";
        const string accent = "#D65F54";

        return
        [
            Part("body", "机身", "box", 0, 3.2, 0, 3.4, 3.8, 2.4, shell, 0.58, 0.3),
            Part("head", "头部", "box", 0, 5.9, 0, 2.5, 1.7, 2, shell, 0.58, 0.3),
            Part("visor", "面罩", "box", 0, 5.95, -1.03, 1.6, 0.55, 0.12, accent, 0.22, 0.32),
            Part("arm-l", "左臂", "cylinder", -2.25, 3.3, 0, 0.68, 3.6, 0.68, joint, 0.7, 0.22, 0, 0, -8),
            Part("arm-r", "右臂", "cylinder", 2.25, 3.3, 0, 0.68, 3.6, 0.68, joint, 0.7, 0.22, 0, 0, 8),
            Part("leg-l", "左腿", "cylinder", -0.9, 0.95, 0, 0.82, 1.9, 0.82, joint, 0.7, 0.22),
            Part("leg-r", "右腿", "cylinder", 0.9, 0.95, 0, 0.82, 1.9, 0.82, joint, 0.7, 0.22),
        ];
    }

    private static ScenePart Part(
        string id,
        string name,
        string primitive,
        double x,
        double y,
        double z,
        double sx,
        double sy,
        double sz,
        string color,
        double metalness,
        double roughness,
        double rx = 0,
        double ry = 0,
        double rz = 0) => new()
        {
            Id = id,
            Name = name,
            Primitive = primitive,
            Position = new Vector3Value { X = x, Y = y, Z = z },
            Rotation = new Vector3Value { X = rx, Y = ry, Z = rz },
            Scale = new Vector3Value { X = sx, Y = sy, Z = sz },
            Material = new SceneMaterial
            {
                Color = color,
                Metalness = metalness,
                Roughness = roughness,
            },
        };
}
