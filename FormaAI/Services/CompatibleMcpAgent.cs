using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FormaAI.Models;

namespace FormaAI.Services;

public sealed class CompatibleMcpAgent : IAiAgent
{
    private const int MaximumTurns = 12;

    private const string SystemPrompt = """
        You are the Agent controlling the Forma AI Windows 3D application through MCP tools.
        Reply to the user in concise Chinese. Use MCP tools for every scene change; never describe an edit without executing it.
        Call scene_get before editing existing parts. Build complex objects from supported primitives with stable descriptive IDs.
        Keep geometry near the origin and above y=0. Use meter-like units. Call scene_fit_view after structural changes.
        Do not emit scripts, file operations, or unsupported geometry. Use export tools only when the user explicitly requests export.
        """;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient httpClient;
    private readonly AiServiceSettings settings;
    private readonly string apiKey;
    private readonly IFormaMcpClient mcpClient;

    public CompatibleMcpAgent(
        HttpClient httpClient,
        AiServiceSettings settings,
        string apiKey,
        IFormaMcpClient mcpClient)
    {
        this.httpClient = httpClient;
        this.settings = settings.Clone();
        this.apiKey = apiKey;
        this.mcpClient = mcpClient;
    }

    public async Task<AgentRunResult> RunAsync(string prompt, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(settings.Endpoint, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("AI 接口地址无效。");
        }

        if (string.IsNullOrWhiteSpace(settings.Model))
        {
            throw new InvalidOperationException("尚未配置 AI 模型名称。");
        }

        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = SystemPrompt },
            new JsonObject { ["role"] = "user", ["content"] = prompt },
        };
        var tools = CreateToolDefinitions();
        var activities = new List<string>();

        for (var turn = 0; turn < MaximumTurns; turn++)
        {
            using var response = await SendAsync(endpoint, messages, tools, cancellationToken);
            var assistant = GetAssistantMessage(response.RootElement);
            messages.Add(JsonNode.Parse(assistant.GetRawText()));

            if (!assistant.TryGetProperty("tool_calls", out var toolCalls) || toolCalls.GetArrayLength() == 0)
            {
                var content = assistant.TryGetProperty("content", out var contentElement) &&
                    contentElement.ValueKind == JsonValueKind.String
                    ? contentElement.GetString()?.Trim()
                    : null;
                return new AgentRunResult
                {
                    Message = string.IsNullOrWhiteSpace(content)
                        ? activities.Count == 0 ? "没有需要执行的模型修改。" : "模型修改已完成。"
                        : content,
                    Activities = activities,
                };
            }

            foreach (var toolCall in toolCalls.EnumerateArray())
            {
                var callId = toolCall.GetProperty("id").GetString()
                    ?? throw new InvalidOperationException("AI 工具调用缺少 ID。");
                var function = toolCall.GetProperty("function");
                var toolName = function.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("AI 工具调用缺少名称。");
                if (!mcpClient.Tools.Any(tool => tool.Name == toolName))
                {
                    throw new InvalidOperationException($"AI 请求了未知 MCP 工具：{toolName}");
                }

                var argumentsText = function.GetProperty("arguments").GetString() ?? "{}";
                using var argumentsDocument = JsonDocument.Parse(argumentsText);
                var result = await mcpClient.CallToolAsync(
                    toolName,
                    argumentsDocument.RootElement.Clone(),
                    cancellationToken);
                activities.Add(result);
                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = callId,
                    ["content"] = result,
                });
            }
        }

        throw new InvalidOperationException("AI 工具调用次数过多，已停止本次修改。");
    }

    private JsonArray CreateToolDefinitions()
    {
        var tools = new JsonArray();
        foreach (var tool in mcpClient.Tools)
        {
            tools.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["parameters"] = JsonNode.Parse(tool.InputSchema.GetRawText()),
                },
            });
        }

        return tools;
    }

    private async Task<JsonDocument> SendAsync(
        Uri endpoint,
        JsonArray messages,
        JsonArray tools,
        CancellationToken cancellationToken)
    {
        var payload = new JsonObject
        {
            ["model"] = settings.Model.Trim(),
            ["messages"] = messages.DeepClone(),
            ["tools"] = tools.DeepClone(),
            ["tool_choice"] = "auto",
            ["temperature"] = 0.1,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload.ToJsonString(JsonOptions), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }

        // Network work remains asynchronous so tool planning never blocks the WinUI thread.
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"AI 服务返回 {(int)response.StatusCode}：{TrimForDisplay(responseText)}");
        }

        try
        {
            return JsonDocument.Parse(responseText);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("AI 服务返回了无效 JSON。", exception);
        }
    }

    private static JsonElement GetAssistantMessage(JsonElement root)
    {
        if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out var message))
        {
            return message;
        }

        throw new InvalidOperationException("AI 响应中没有 assistant message。");
    }

    private static string TrimForDisplay(string text)
    {
        const int maximumLength = 240;
        var compact = text.ReplaceLineEndings(" ").Trim();
        return compact.Length <= maximumLength ? compact : $"{compact[..maximumLength]}...";
    }
}
