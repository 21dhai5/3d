using System.Text.Json;
using FormaAI.Models;

namespace FormaAI.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly string settingsPath;

    public SettingsStore()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        settingsPath = Path.Combine(appData, "FormaAI", "settings.json");
    }

    public async Task<AiServiceSettings> LoadAsync()
    {
        if (!File.Exists(settingsPath))
        {
            return new AiServiceSettings();
        }

        try
        {
            await using var stream = File.OpenRead(settingsPath);
            return await JsonSerializer.DeserializeAsync<AiServiceSettings>(stream, JsonOptions)
                ?? new AiServiceSettings();
        }
        catch (JsonException)
        {
            return new AiServiceSettings();
        }
    }

    public async Task SaveAsync(AiServiceSettings settings)
    {
        var directory = Path.GetDirectoryName(settingsPath)
            ?? throw new InvalidOperationException("无法确定设置目录。");
        Directory.CreateDirectory(directory);

        // Credentials are intentionally excluded; only non-secret connection metadata is persisted.
        await using var stream = File.Create(settingsPath);
        await JsonSerializer.SerializeAsync(stream, settings, JsonOptions);
    }
}
