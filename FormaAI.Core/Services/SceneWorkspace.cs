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
    private SceneDocument? transactionStart;
    private bool transactionChanged;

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

    public bool HasActiveTransaction => transactionStart is not null;

    public ToolExecutionResult Apply(IReadOnlyList<ToolCommand> commands)
    {
        var result = gateway.ExecuteBatch(Current, commands);
        if (!result.Success || result.Scene is null)
        {
            return result;
        }

        if (transactionStart is null)
        {
            // A successful AI batch becomes one undo step, regardless of its tool count.
            Push(undoHistory, Current.Clone());
            redoHistory.Clear();
        }
        else
        {
            transactionChanged = true;
        }

        Current = result.Scene;
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public SceneTransaction BeginTransaction()
    {
        if (transactionStart is not null)
        {
            throw new InvalidOperationException("场景事务不能嵌套。");
        }

        transactionStart = Current.Clone();
        transactionChanged = false;
        return new SceneTransaction(this);
    }

    public void Replace(SceneDocument scene, bool recordHistory = true)
    {
        EnsureNoTransaction();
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
        EnsureNoTransaction();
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
        EnsureNoTransaction();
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

    private void CommitTransaction()
    {
        if (transactionStart is null)
        {
            return;
        }

        if (transactionChanged)
        {
            Push(undoHistory, transactionStart);
            redoHistory.Clear();
        }

        transactionStart = null;
        transactionChanged = false;
    }

    private void RollbackTransaction()
    {
        if (transactionStart is null)
        {
            return;
        }

        var restore = transactionStart;
        var changed = transactionChanged;
        transactionStart = null;
        transactionChanged = false;
        if (!changed)
        {
            return;
        }

        Current = restore;
        SceneChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureNoTransaction()
    {
        if (transactionStart is not null)
        {
            throw new InvalidOperationException("AI 正在修改场景，请稍后再试。");
        }
    }

    public sealed class SceneTransaction : IDisposable
    {
        private SceneWorkspace? workspace;
        private bool committed;

        internal SceneTransaction(SceneWorkspace workspace)
        {
            this.workspace = workspace;
        }

        public void Commit()
        {
            if (workspace is null)
            {
                throw new ObjectDisposedException(nameof(SceneTransaction));
            }

            workspace.CommitTransaction();
            committed = true;
        }

        public void Dispose()
        {
            if (workspace is null)
            {
                return;
            }

            if (!committed)
            {
                workspace.RollbackTransaction();
            }

            workspace = null;
        }
    }
}
