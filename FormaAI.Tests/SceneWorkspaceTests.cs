using FormaAI.Models;
using FormaAI.Services;

namespace FormaAI.Tests;

public sealed class SceneWorkspaceTests
{
    [Fact]
    public void ApplyUndoRedoAndSerializationPreserveSceneState()
    {
        var gateway = new SceneToolGateway();
        var workspace = new SceneWorkspace(SceneTemplates.CreateStarterScene(), gateway);
        var commands = new ToolCommand[]
        {
            new()
            {
                Tool = "scene.replace_template",
                Template = "robot",
                Name = "测试机器人",
            },
        };

        var result = workspace.Apply(commands);

        Assert.True(result.Success);
        Assert.Equal("测试机器人", workspace.Current.Name);
        Assert.True(workspace.CanUndo);

        Assert.True(workspace.Undo());
        Assert.Equal("弧线休闲椅", workspace.Current.Name);
        Assert.True(workspace.CanRedo);

        Assert.True(workspace.Redo());
        Assert.Equal("测试机器人", workspace.Current.Name);

        var json = workspace.Serialize();
        var restored = workspace.Deserialize(json);
        Assert.Equal(workspace.Current.Name, restored.Name);
        Assert.Equal(workspace.Current.Parts.Count, restored.Parts.Count);
        Assert.Equal(workspace.Current.Parts[0].Id, restored.Parts[0].Id);
    }

    [Fact]
    public void DeserializeRejectsDuplicatePartIdentifiers()
    {
        var gateway = new SceneToolGateway();
        var workspace = new SceneWorkspace(SceneTemplates.CreateStarterScene(), gateway);
        const string json = """
            {
              "version": 1,
              "name": "无效场景",
              "background": "studio",
              "showGrid": true,
              "parts": [
                {
                  "id": "same",
                  "name": "部件一",
                  "primitive": "box",
                  "position": { "x": 0, "y": 1, "z": 0 },
                  "rotation": { "x": 0, "y": 0, "z": 0 },
                  "scale": { "x": 1, "y": 1, "z": 1 },
                  "material": { "color": "#202323", "metalness": 0, "roughness": 1 },
                  "visible": true
                },
                {
                  "id": "same",
                  "name": "部件二",
                  "primitive": "sphere",
                  "position": { "x": 0, "y": 2, "z": 0 },
                  "rotation": { "x": 0, "y": 0, "z": 0 },
                  "scale": { "x": 1, "y": 1, "z": 1 },
                  "material": { "color": "#D86C5B", "metalness": 0, "roughness": 1 },
                  "visible": true
                }
              ]
            }
            """;

        var exception = Assert.Throws<InvalidOperationException>(() => workspace.Deserialize(json));

        Assert.Contains("ID 重复", exception.Message);
    }
}
