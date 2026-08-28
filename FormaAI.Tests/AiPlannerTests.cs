using FormaAI.Models;
using FormaAI.Services;

namespace FormaAI.Tests;

public sealed class AiPlannerTests
{
    [Fact]
    public async Task LocalPlannerCombinesGeometryMaterialAndSceneIntent()
    {
        var planner = new LocalPromptPlanner();
        var gateway = new SceneToolGateway();

        var plan = await planner.PlanAsync(
            "生成一盏现代工作台灯，改成哑光黑色，隐藏网格",
            SceneTemplates.CreateStarterScene(),
            CancellationToken.None);
        var execution = gateway.ExecuteBatch(SceneTemplates.CreateStarterScene(), plan.Commands);

        Assert.True(execution.Success);
        Assert.NotNull(execution.Scene);
        Assert.Equal("工作台灯", execution.Scene.Name);
        Assert.False(execution.Scene.ShowGrid);
        Assert.All(execution.Scene.Parts, part =>
        {
            Assert.Equal("#202323", part.Material.Color);
            Assert.Equal(0.82, part.Material.Roughness, 2);
        });
    }

}
