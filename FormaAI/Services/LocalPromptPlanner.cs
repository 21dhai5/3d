using FormaAI.Models;

namespace FormaAI.Services;

public sealed class LocalPromptPlanner : IAiPlanner
{
    private static readonly (string Word, string Hex)[] ColorWords =
    [
        ("珊瑚红", "#D86C5B"),
        ("红色", "#D65F54"),
        ("橙色", "#E08A45"),
        ("黄色", "#E2B449"),
        ("绿色", "#3F7A63"),
        ("青色", "#315E5A"),
        ("蓝色", "#4B6F9C"),
        ("紫色", "#76558C"),
        ("白色", "#E7E5DF"),
        ("灰色", "#777C7A"),
        ("黑色", "#202323"),
        ("金色", "#C79A42"),
    ];

    public Task<PlanningResult> PlanAsync(
        string prompt,
        SceneDocument scene,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = prompt.Trim();
        var commands = new List<ToolCommand>();
        var actions = new List<string>();

        if (ContainsAny(text, "清空", "全部删除", "重新开始"))
        {
            commands.Add(new ToolCommand { Tool = "scene.clear" });
            actions.Add("清空场景");
        }

        var template = FindTemplate(text);
        if (template is not null)
        {
            commands.Add(new ToolCommand
            {
                Tool = "scene.replace_template",
                Template = template.Value.Code,
                Name = template.Value.Name,
            });
            actions.Add($"生成{template.Value.Name}");
        }
        else
        {
            AddPrimitiveCommand(text, scene, commands, actions);
        }

        AddTransformCommands(text, scene, commands, actions);
        AddMaterialCommands(text, commands, actions);
        AddSceneCommands(text, commands, actions);

        var message = actions.Count == 0
            ? "这条指令需要外部 AI 进一步拆解。请在设置中连接兼容服务，或换成更明确的几何、颜色、材质和尺寸描述。"
            : $"准备{string.Join("、", actions)}。";

        return Task.FromResult(new PlanningResult { Message = message, Commands = commands });
    }

    private static (string Code, string Name)? FindTemplate(string text)
    {
        if (ContainsAny(text, "椅子", "座椅", "椅"))
        {
            return ("chair", "弧线休闲椅");
        }

        if (ContainsAny(text, "桌子", "书桌", "工作桌"))
        {
            return ("table", "轻量工作桌");
        }

        if (ContainsAny(text, "台灯", "灯具", "桌灯"))
        {
            return ("lamp", "工作台灯");
        }

        if (ContainsAny(text, "机器人", "机械人"))
        {
            return ("robot", "桌面机器人");
        }

        return null;
    }

    private static void AddPrimitiveCommand(
        string text,
        SceneDocument scene,
        List<ToolCommand> commands,
        List<string> actions)
    {
        var primitive = ContainsAny(text, "球体", "圆球", "球形") ? "sphere" :
            ContainsAny(text, "圆柱", "柱体") ? "cylinder" :
            ContainsAny(text, "圆锥", "锥体") ? "cone" :
            ContainsAny(text, "圆环", "环形") ? "torus" :
            ContainsAny(text, "立方体", "方块", "盒子") ? "box" : null;

        if (primitive is null || !ContainsAny(text, "生成", "创建", "添加", "放一个", "做一个"))
        {
            return;
        }

        var index = scene.Parts.Count + 1;
        commands.Add(new ToolCommand
        {
            Tool = "model.add",
            Id = $"ai-part-{index}",
            Name = $"AI 部件 {index}",
            Primitive = primitive,
            Position = new Vector3Value { Y = 1 },
            Scale = new Vector3Value { X = 2, Y = 2, Z = 2 },
        });
        actions.Add("添加几何体");
    }

    private static void AddTransformCommands(
        string text,
        SceneDocument scene,
        List<ToolCommand> commands,
        List<string> actions)
    {
        if (scene.Parts.Count == 0 && commands.All(command => command.Tool != "scene.replace_template"))
        {
            return;
        }

        if (ContainsAny(text, "大一点", "放大", "更大"))
        {
            commands.Add(new ToolCommand
            {
                Tool = "model.update",
                Target = "*",
                ScaleMultiplier = new Vector3Value { X = 1.2, Y = 1.2, Z = 1.2 },
            });
            actions.Add("整体放大");
        }
        else if (ContainsAny(text, "小一点", "缩小", "更小"))
        {
            commands.Add(new ToolCommand
            {
                Tool = "model.update",
                Target = "*",
                ScaleMultiplier = new Vector3Value { X = 0.82, Y = 0.82, Z = 0.82 },
            });
            actions.Add("整体缩小");
        }

        if (ContainsAny(text, "旋转", "转一下", "换个角度"))
        {
            commands.Add(new ToolCommand
            {
                Tool = "model.update",
                Target = "*",
                RotationDelta = new Vector3Value { Y = 30 },
            });
            actions.Add("旋转模型");
        }

        if (ContainsAny(text, "删除最后", "删掉最后"))
        {
            var target = scene.Parts.LastOrDefault()?.Id;
            if (target is not null)
            {
                commands.Add(new ToolCommand { Tool = "model.remove", Target = target });
                actions.Add("删除最后一个部件");
            }
        }
    }

    private static void AddMaterialCommands(
        string text,
        List<ToolCommand> commands,
        List<string> actions)
    {
        var color = ColorWords.FirstOrDefault(item => text.Contains(item.Word, StringComparison.Ordinal));
        var hasColor = color != default;
        var metallic = ContainsAny(text, "金属", "金属感", "金属质感");
        var matte = ContainsAny(text, "哑光", "磨砂");
        var glossy = ContainsAny(text, "亮面", "光滑", "高光");

        if (!hasColor && !metallic && !matte && !glossy)
        {
            return;
        }

        commands.Add(new ToolCommand
        {
            Tool = "material.apply",
            Target = "*",
            Color = hasColor ? color.Hex : null,
            Metalness = metallic ? 0.82 : null,
            Roughness = matte ? 0.82 : glossy ? 0.18 : null,
        });
        actions.Add("更新材质");
    }

    private static void AddSceneCommands(
        string text,
        List<ToolCommand> commands,
        List<string> actions)
    {
        var hideGrid = ContainsAny(text, "隐藏网格", "不要网格", "关闭网格");
        var showGrid = ContainsAny(text, "显示网格", "打开网格");
        var dark = ContainsAny(text, "深色背景", "黑色背景");
        var light = ContainsAny(text, "浅色背景", "白色背景");

        if (!hideGrid && !showGrid && !dark && !light)
        {
            return;
        }

        commands.Add(new ToolCommand
        {
            Tool = "scene.update",
            ShowGrid = hideGrid ? false : showGrid ? true : null,
            Background = dark ? "dark" : light ? "light" : null,
        });
        actions.Add("调整场景");
    }

    private static bool ContainsAny(string text, params string[] words) =>
        words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
}
