namespace FormaAI.Models;

public sealed class ChatMessage
{
    public string Sender { get; init; } = string.Empty;

    public string Body { get; init; } = string.Empty;

    public string TimeText { get; init; } = DateTime.Now.ToString("HH:mm");
}

public sealed class AiServiceSettings
{
    public bool Enabled { get; set; }

    public string Endpoint { get; set; } = "http://localhost:11434/v1/chat/completions";

    public string Model { get; set; } = "qwen2.5-coder:7b";

    public AiServiceSettings Clone() => new()
    {
        Enabled = Enabled,
        Endpoint = Endpoint,
        Model = Model,
    };
}
