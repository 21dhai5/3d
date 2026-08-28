using System.Text.Encodings.Web;
using System.Text.Json;
using FormaAI.Models;

namespace FormaAI.Services;

public sealed class SceneWorkspace
{
    private const int HistoryLimit = 50;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    private readonly SceneToolGateway gateway;
    private readonly List<SceneDocument> undoHistory = [];
    private readonly List<SceneDocument> redoHistory = [];

    public SceneWorkspace(SceneDocument initialScene, SceneToolGateway gateway)
    {
        this.gateway = gateway;
        gateway.ValidateScene(initialScene);
        Current = initialScene.Clone();
    }

    public event EventHandler? SceneChanged;

    public SceneDocument Current { get; private set; }

    public bool CanUndo => undoHistory.Count > 0;

    public bool CanRedo => redoHistory.Count > 0;

    public ToolExecutionResult Apply(IReadOnlyList<ToolCommand> commands)
    {
        var result = gateway.ExecuteBatch(Current, commands);
        if (!result.Success || result.Scene is null)
        {
            return result;
        }

        // A successful AI batch becomes one undo step, regardless of its tool count.
        Push(undoHistory, Current.Clone());
        redoHistory.Clear();
        Current = result.Scene;
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public void Replace(SceneDocument scene, bool recordHistory = true)
    {
        gateway.ValidateScene(scene);
        if (recordHistory)
        {
            Push(undoHistory, Current.Clone());
        }

        redoHistory.Clear();
        Current = scene.Clone();
        SceneChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        Push(redoHistory, Current.Clone());
        Current = Pop(undoHistory);
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        Push(undoHistory, Current.Clone());
        Current = Pop(redoHistory);
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public string Serialize() => JsonSerializer.Serialize(Current, JsonOptions);

    public SceneDocument Deserialize(string json)
    {
        var scene = JsonSerializer.Deserialize<SceneDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("场景文件内容为空。");
        gateway.ValidateScene(scene);
        return scene;
    }

    private static void Push(List<SceneDocument> history, SceneDocument scene)
    {
        history.Add(scene);
        if (history.Count > HistoryLimit)
        {
            history.RemoveAt(0);
        }
    }

    private static SceneDocument Pop(List<SceneDocument> history)
    {
        var index = history.Count - 1;
        var scene = history[index];
        history.RemoveAt(index);
        return scene;
    }
}
