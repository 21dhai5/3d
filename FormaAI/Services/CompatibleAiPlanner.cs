using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using FormaAI.Models;

namespace FormaAI.Services;

public sealed class CompatibleAiPlanner : IAiPlanner
{
    private const string SystemPrompt = """
        You are the modeling planner for a Windows 3D application. Return JSON only.
        The exact shape is {"message":"brief Chinese result","commands":[...]}.
        Allowed commands and fields:
        - scene.replace_template: template chair|table|lamp|robot, optional name
        - scene.clear
        - scene.update: optional name, background studio|light|dark, showGrid
        - model.add: id, name, primitive box|sphere|cylinder|cone|torus, position{x,y,z}, rotation{x,y,z} in degrees, scale{x,y,z}, color #RRGGBB, metalness 0..1, roughness 0..1
        - model.update: target id or *, optional position, positionDelta, rotation, rotationDelta, scale, scaleMultiplier, visible
        - model.remove: target id or *
        - material.apply: target id or *, optional color #RRGGBB, metalness 0..1, roughness 0..1
        Use meters-like scene units, keep objects near the origin and above y=0, and reuse existing IDs when editing.
        Never include markdown, code fences, prose outside JSON, file operations, scripts, or unsupported tools.
        """;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient httpClient;
    private readonly AiServiceSettings settings;
    private readonly string apiKey;

    public CompatibleAiPlanner(HttpClient httpClient, AiServiceSettings settings, string apiKey)
    {
        this.httpClient = httpClient;
        this.settings = settings.Clone();
        this.apiKey = apiKey;
    }

    public async Task<PlanningResult> PlanAsync(
        string prompt,
        SceneDocument scene,
        CancellationToken cancellationToken)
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

        var sceneJson = JsonSerializer.Serialize(scene, JsonOptions);
        var payload = new
        {
            model = settings.Model.Trim(),
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = $"Current scene:\n{sceneJson}\n\nUser request:\n{prompt}" },
            },
            temperature = 0.15,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }

        // Network work stays asynchronous so the WinUI thread remains responsive.
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"AI 服务返回 {(int)response.StatusCode}：{TrimForDisplay(responseText)}");
        }

        var content = ExtractAssistantContent(responseText);
        var json = ExtractJsonObject(content);
        var result = JsonSerializer.Deserialize<PlanningResult>(json, JsonOptions)
            ?? throw new InvalidOperationException("AI 返回了空的规划结果。");

        result.Message = string.IsNullOrWhiteSpace(result.Message) ? "模型修改已规划。" : result.Message.Trim();
        result.Commands ??= [];
        return result;
    }

    private static string ExtractAssistantContent(string responseText)
    {
        using var document = JsonDocument.Parse(responseText);
        var root = document.RootElement;

        if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out var message) &&
            message.TryGetProperty("content", out var content) &&
            content.ValueKind == JsonValueKind.String)
        {
            return content.GetString() ?? string.Empty;
        }

        if (root.TryGetProperty("output_text", out var outputText) && outputText.ValueKind == JsonValueKind.String)
        {
            return outputText.GetString() ?? string.Empty;
        }

        throw new InvalidOperationException("AI 响应中没有可读取的文本内容。");
    }

    private static string ExtractJsonObject(string content)
    {
        var first = content.IndexOf('{');
        var last = content.LastIndexOf('}');
        if (first < 0 || last <= first)
        {
            throw new InvalidOperationException("AI 没有返回有效的 JSON 工具计划。");
        }

        return content[first..(last + 1)];
    }

    private static string TrimForDisplay(string text)
    {
        const int maximumLength = 240;
        var compact = text.ReplaceLineEndings(" ").Trim();
        return compact.Length <= maximumLength ? compact : $"{compact[..maximumLength]}...";
    }
}
