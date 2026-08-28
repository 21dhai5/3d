using FormaAI.Models;

namespace FormaAI.Services;

public sealed class LocalMcpAgent : IAiAgent
{
    private readonly LocalPromptPlanner planner;
    private readonly IFormaMcpClient mcpClient;
    private readonly Func<SceneDocument> getScene;

    public LocalMcpAgent(
        LocalPromptPlanner planner,
        IFormaMcpClient mcpClient,
        Func<SceneDocument> getScene)
    {
        this.planner = planner;
        this.mcpClient = mcpClient;
        this.getScene = getScene;
    }

    public async Task<AgentRunResult> RunAsync(string prompt, CancellationToken cancellationToken)
    {
        var plan = await planner.PlanAsync(prompt, getScene(), cancellationToken);
        var activities = new List<string>(plan.Commands.Count);

        // Even the offline planner executes through the same MCP boundary as an external Agent.
        foreach (var command in plan.Commands)
        {
            var invocation = ToolCommandMcpMapper.Map(command);
            activities.Add(await mcpClient.CallToolAsync(
                invocation.Tool,
                invocation.Arguments,
                cancellationToken));
        }

        if (plan.Commands.Any(command => command.Tool is
                "scene.replace_template" or "scene.clear" or "model.add" or "model.remove"))
        {
            var empty = System.Text.Json.JsonSerializer.SerializeToElement(new { });
            activities.Add(await mcpClient.CallToolAsync(
                FormaAI.Mcp.FormaMcpToolNames.SceneFitView,
                empty,
                cancellationToken));
        }

        return new AgentRunResult { Message = plan.Message, Activities = activities };
    }
}
