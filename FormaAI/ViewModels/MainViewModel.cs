using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using FormaAI.Models;

namespace FormaAI.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private bool isBusy;
    private string rendererStatus = "正在启动渲染器";
    private string aiMode = "本地 MCP Agent";
    private string mcpStatus = "正在启动 MCP 工具服务";

    public ObservableCollection<ChatMessage> Messages { get; } =
    [
        new ChatMessage
        {
            Sender = "Forma AI",
            Body = "已加载「弧线休闲椅」场景。下一步想改什么？",
        },
    ];

    public bool IsBusy
    {
        get => isBusy;
        set => SetField(ref isBusy, value);
    }

    public string RendererStatus
    {
        get => rendererStatus;
        set => SetField(ref rendererStatus, value);
    }

    public string AiMode
    {
        get => aiMode;
        set => SetField(ref aiMode, value);
    }

    public string McpStatus
    {
        get => mcpStatus;
        set => SetField(ref mcpStatus, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
