namespace FormaAI.Services;

public interface IAiAgent
{
    Task<AgentRunResult> RunAsync(string prompt, CancellationToken cancellationToken);
}

public sealed class AgentRunResult
{
    public string Message { get; init; } = string.Empty;

    public List<string> Activities { get; init; } = [];
}
