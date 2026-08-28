using FormaAI.Models;
using FormaAI.Services;

namespace FormaAI.Tests;

public sealed class SceneToolGatewayTests
{
    [Fact]
    public void ExecuteBatchRejectsTheWholeBatchWhenOneCommandIsInvalid()
    {
        var gateway = new SceneToolGateway();
        var source = SceneTemplates.CreateStarterScene();
        var originalColor = source.Parts[0].Material.Color;
        var commands = new ToolCommand[]
        {
            new()
            {
                Tool = "material.apply",
                Target = "*",
                Color = "#202323",
            },
            new()
            {
                Tool = "model.update",
                Target = "missing-part",
                ScaleMultiplier = new Vector3Value { X = 2, Y = 2, Z = 2 },
            },
        };

        var result = gateway.ExecuteBatch(source, commands);

        Assert.False(result.Success);
        Assert.Null(result.Scene);
        Assert.Equal(originalColor, source.Parts[0].Material.Color);
        Assert.Contains("missing-part", result.Error);
    }

    [Fact]
    public void ExecuteBatchAppliesTemplateAndMaterialCommands()
    {
        var gateway = new SceneToolGateway();
        var source = SceneTemplates.CreateStarterScene();
        var commands = new ToolCommand[]
        {
            new()
            {
                Tool = "scene.replace_template",
                Template = "lamp",
                Name = "测试台灯",
            },
            new()
            {
                Tool = "material.apply",
                Target = "*",
                Color = "#202323",
                Roughness = 0.82,
            },
        };

        var result = gateway.ExecuteBatch(source, commands);

        Assert.True(result.Success);
        Assert.NotNull(result.Scene);
        Assert.Equal("测试台灯", result.Scene.Name);
        Assert.Equal(4, result.Scene.Parts.Count);
        Assert.All(result.Scene.Parts, part =>
        {
            Assert.Equal("#202323", part.Material.Color);
            Assert.Equal(0.82, part.Material.Roughness, 2);
        });
    }
}
