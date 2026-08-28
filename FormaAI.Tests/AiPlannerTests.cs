using System.Net;
using System.Text;
using System.Text.Json;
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

    [Fact]
    public async Task CompatiblePlannerParsesAChatCompletionsResponse()
    {
        const string responseJson = """
            {
              "choices": [
                {
                  "message": {
                    "content": "{\"message\":\"已规划修改\",\"commands\":[{\"tool\":\"material.apply\",\"target\":\"*\",\"color\":\"#202323\"}]}"
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler(responseJson);
        using var client = new HttpClient(handler);
        var settings = new AiServiceSettings
        {
            Enabled = true,
            Endpoint = "https://example.test/v1/chat/completions",
            Model = "test-model",
        };
        var planner = new CompatibleAiPlanner(client, settings, "test-key");

        var result = await planner.PlanAsync(
            "改成黑色",
            SceneTemplates.CreateStarterScene(),
            CancellationToken.None);

        Assert.Equal("已规划修改", result.Message);
        var command = Assert.Single(result.Commands);
        Assert.Equal("material.apply", command.Tool);
        Assert.Equal("#202323", command.Color);
        using var requestDocument = JsonDocument.Parse(handler.RequestBody);
        var userMessage = requestDocument.RootElement
            .GetProperty("messages")[1]
            .GetProperty("content")
            .GetString();
        Assert.Contains("弧线休闲椅", userMessage);
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal("test-key", handler.AuthorizationParameter);
    }

    private sealed class StubHttpMessageHandler(string responseJson) : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;

        public string? AuthorizationScheme { get; private set; }

        public string? AuthorizationParameter { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            // Capture the contract sent to the compatible AI service for assertions.
            RequestBody = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            AuthorizationScheme = request.Headers.Authorization?.Scheme;
            AuthorizationParameter = request.Headers.Authorization?.Parameter;

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json"),
            };
        }
    }
}
