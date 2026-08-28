using System.Collections.Specialized;
using FormaAI.Models;
using FormaAI.Services;
using FormaAI.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Input;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace FormaAI.Views;

public sealed partial class MainPage : Page
{
    private readonly SceneToolGateway toolGateway = new();
    private readonly LocalPromptPlanner localPlanner = new();
    private readonly SettingsStore settingsStore = new();
    private readonly HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly SceneWorkspace workspace;
    private readonly string appMcpSource = $"app-{Guid.NewGuid():N}";

    private RendererBridge? rendererBridge;
    private SceneMcpHost? mcpHost;
    private FormaMcpClient? mcpClient;
    private AiServiceSettings aiSettings = new();
    private CancellationTokenSource? promptCancellation;
    private string apiKey = Environment.GetEnvironmentVariable("FORMA_AI_API_KEY") ?? string.Empty;
    private bool initialized;
    private bool fitNextScene = true;
    private bool chatPaneManuallyClosed;
    private bool narrowLayout;

    public MainPage()
    {
        ViewModel = new MainViewModel();
        workspace = new SceneWorkspace(SceneTemplates.CreateStarterScene(), toolGateway);

        InitializeComponent();
        workspace.SceneChanged += OnWorkspaceSceneChanged;
        ViewModel.Messages.CollectionChanged += OnMessagesChanged;
        ActualThemeChanged += OnActualThemeChanged;
        UpdateSceneSummary();
    }

    public MainViewModel ViewModel { get; }

    private async void OnPageLoaded(object sender, RoutedEventArgs args)
    {
        if (initialized)
        {
            return;
        }

        initialized = true;
        ApplyWorkspaceLayout(ActualWidth);
        aiSettings = await settingsStore.LoadAsync();
        UpdateAiMode();

        try
        {
            rendererBridge = new RendererBridge(ModelWebView);
            rendererBridge.Ready += OnRendererReady;
            rendererBridge.Failed += OnRendererFailed;
            await rendererBridge.InitializeAsync();
            await rendererBridge.SetThemeAsync(GetRendererTheme());
            await rendererBridge.SetSceneAsync(workspace.Current, true);

            // The pipe host makes this live window the execution target for app and external Codex MCP clients.
            mcpHost = new SceneMcpHost(
                DispatcherQueue,
                workspace,
                () => rendererBridge,
                shouldFit => fitNextScene = shouldFit,
                appMcpSource);
            mcpHost.Failed += OnMcpHostFailed;
            mcpHost.Start();
            ViewModel.McpStatus = "MCP 工具服务已就绪";
        }
        catch (Exception exception)
        {
            ViewModel.RendererStatus = "渲染器启动失败";
            ShowStatus(exception.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnPageUnloaded(object sender, RoutedEventArgs args)
    {
        promptCancellation?.Cancel();
        promptCancellation?.Dispose();
        promptCancellation = null;

        if (mcpClient is not null)
        {
            await mcpClient.DisposeAsync();
            mcpClient = null;
        }

        if (mcpHost is not null)
        {
            mcpHost.Failed -= OnMcpHostFailed;
            await mcpHost.DisposeAsync();
            mcpHost = null;
        }

        if (rendererBridge is not null)
        {
            rendererBridge.Ready -= OnRendererReady;
            rendererBridge.Failed -= OnRendererFailed;
            rendererBridge.Dispose();
            rendererBridge = null;
        }

        workspace.SceneChanged -= OnWorkspaceSceneChanged;
        ViewModel.Messages.CollectionChanged -= OnMessagesChanged;
        ActualThemeChanged -= OnActualThemeChanged;
        httpClient.Dispose();
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs args)
    {
        ApplyWorkspaceLayout(args.NewSize.Width);
    }

    private async void OnSendClicked(object sender, RoutedEventArgs args)
    {
        await ProcessPromptAsync();
    }

    private async void OnQuickPromptClicked(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: string prompt })
        {
            PromptBox.Text = prompt;
            await ProcessPromptAsync();
        }
    }

    private async void OnPromptKeyDown(object sender, KeyRoutedEventArgs args)
    {
        var shiftState = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift);
        var shiftPressed = shiftState.HasFlag(CoreVirtualKeyStates.Down);
        if (args.Key == VirtualKey.Enter && !shiftPressed)
        {
            args.Handled = true;
            await ProcessPromptAsync();
        }
    }

    private async Task ProcessPromptAsync()
    {
        var prompt = PromptBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(prompt) || ViewModel.IsBusy)
        {
            return;
        }

        PromptBox.Text = string.Empty;
        ViewModel.Messages.Add(new ChatMessage { Sender = "你", Body = prompt });
        SetBusy(true);

        promptCancellation?.Cancel();
        promptCancellation?.Dispose();
        promptCancellation = new CancellationTokenSource();

        try
        {
            var result = await RunAgentAsync(prompt, promptCancellation.Token);
            var activityText = result.Activities.Count == 0
                ? string.Empty
                : $"\n\n已完成：{string.Join("；", result.Activities)}";
            ViewModel.Messages.Add(new ChatMessage
            {
                Sender = "Forma AI",
                Body = $"{result.Message}{activityText}",
            });
        }
        catch (OperationCanceledException)
        {
            ViewModel.Messages.Add(new ChatMessage { Sender = "Forma AI", Body = "本次修改已取消。" });
        }
        catch (Exception exception)
        {
            ViewModel.Messages.Add(new ChatMessage
            {
                Sender = "Forma AI",
                Body = $"未修改模型：{exception.Message}",
            });
            ShowStatus(exception.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
            PromptBox.Focus(FocusState.Programmatic);
        }
    }

    private async Task<AgentRunResult> RunAgentAsync(string prompt, CancellationToken cancellationToken)
    {
        var client = await EnsureMcpClientAsync(cancellationToken);
        if (!aiSettings.Enabled)
        {
            var localAgent = new LocalMcpAgent(localPlanner, client, () => workspace.Current.Clone());
            return await RunTransactionAsync(localAgent, prompt, cancellationToken);
        }

        try
        {
            var remoteAgent = new CompatibleMcpAgent(httpClient, aiSettings, apiKey, client);
            return await RunTransactionAsync(remoteAgent, prompt, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed remote run is rolled back before the offline MCP Agent starts a fresh transaction.
            ShowStatus($"外部 AI 暂不可用，已切换本地 MCP Agent：{exception.Message}", InfoBarSeverity.Warning);
            var localAgent = new LocalMcpAgent(localPlanner, client, () => workspace.Current.Clone());
            return await RunTransactionAsync(localAgent, prompt, cancellationToken);
        }
    }

    private async Task<AgentRunResult> RunTransactionAsync(
        IAiAgent agent,
        string prompt,
        CancellationToken cancellationToken)
    {
        using var transaction = workspace.BeginTransaction();
        var result = await agent.RunAsync(prompt, cancellationToken);
        transaction.Commit();
        return result;
    }

    private async Task<FormaMcpClient> EnsureMcpClientAsync(CancellationToken cancellationToken)
    {
        if (mcpClient is not null)
        {
            return mcpClient;
        }

        ViewModel.McpStatus = "正在连接 MCP Server";
        try
        {
            mcpClient = await FormaMcpClient.CreateAsync(appMcpSource, cancellationToken);
            ViewModel.McpStatus = $"MCP 已连接 · {mcpClient.Tools.Count} 个工具";
            return mcpClient;
        }
        catch
        {
            ViewModel.McpStatus = "MCP 连接失败";
            throw;
        }
    }

    private void OnToggleChatPaneClicked(object sender, RoutedEventArgs args)
    {
        var opening = ChatPaneHost.Visibility != Visibility.Visible;
        chatPaneManuallyClosed = !opening && !narrowLayout;
        ChatPaneHost.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
        ApplyWorkspaceLayout(ActualWidth);
        if (opening)
        {
            PromptBox.Focus(FocusState.Programmatic);
        }
    }

    private void OnCloseChatPaneClicked(object sender, RoutedEventArgs args)
    {
        ChatPaneHost.Visibility = Visibility.Collapsed;
        chatPaneManuallyClosed = !narrowLayout;
        ApplyWorkspaceLayout(ActualWidth);
    }

    private void OnNewSceneClicked(object sender, RoutedEventArgs args)
    {
        fitNextScene = true;
        workspace.Replace(new SceneDocument { Name = "新场景" });
        ViewModel.Messages.Add(new ChatMessage { Sender = "Forma AI", Body = "新场景已准备好。" });
    }

    private async void OnOpenSceneClicked(object sender, RoutedEventArgs args)
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List,
        };
        picker.FileTypeFilter.Add(".json");
        InitializePicker(picker);

        var file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }

        try
        {
            var json = await FileIO.ReadTextAsync(file);
            var scene = workspace.Deserialize(json);
            fitNextScene = true;
            workspace.Replace(scene);
            ShowStatus($"已打开 {file.Name}", InfoBarSeverity.Success);
        }
        catch (Exception exception)
        {
            ShowStatus($"无法打开场景：{exception.Message}", InfoBarSeverity.Error);
        }
    }

    private async void OnSaveSceneClicked(object sender, RoutedEventArgs args)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = MakeSafeFileName(workspace.Current.Name),
        };
        picker.FileTypeChoices.Add("Forma 场景", new List<string> { ".json" });
        InitializePicker(picker);

        var file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            return;
        }

        await FileIO.WriteTextAsync(file, workspace.Serialize());
        ShowStatus($"已保存 {file.Name}", InfoBarSeverity.Success);
    }

    private void OnUndoClicked(object sender, RoutedEventArgs args)
    {
        fitNextScene = false;
        if (workspace.Undo())
        {
            ShowStatus("已撤销上一次 AI 修改", InfoBarSeverity.Informational);
        }
    }

    private void OnRedoClicked(object sender, RoutedEventArgs args)
    {
        fitNextScene = false;
        if (workspace.Redo())
        {
            ShowStatus("已重做 AI 修改", InfoBarSeverity.Informational);
        }
    }

    private async void OnFitViewClicked(object sender, RoutedEventArgs args)
    {
        if (rendererBridge is not null)
        {
            await rendererBridge.FitCameraAsync();
        }
    }

    private async void OnExportGlbClicked(object sender, RoutedEventArgs args)
    {
        if (rendererBridge is null || workspace.Current.Parts.Count == 0)
        {
            ShowStatus("当前场景没有可导出的模型。", InfoBarSeverity.Warning);
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = MakeSafeFileName(workspace.Current.Name),
        };
        picker.FileTypeChoices.Add("GLB 三维模型", new List<string> { ".glb" });
        InitializePicker(picker);

        var file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var bytes = await rendererBridge.ExportGlbAsync(CancellationToken.None);
            await FileIO.WriteBytesAsync(file, bytes);
            ShowStatus($"已导出 {file.Name}", InfoBarSeverity.Success);
        }
        catch (Exception exception)
        {
            ShowStatus($"导出失败：{exception.Message}", InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnSettingsClicked(object sender, RoutedEventArgs args)
    {
        var enabledSwitch = new ToggleSwitch
        {
            Header = "连接外部 AI 服务",
            IsOn = aiSettings.Enabled,
        };
        var endpointBox = new TextBox
        {
            Header = "兼容接口地址",
            Text = aiSettings.Endpoint,
            PlaceholderText = "http://localhost:11434/v1/chat/completions",
        };
        var modelBox = new TextBox
        {
            Header = "模型",
            Text = aiSettings.Model,
            PlaceholderText = "模型名称",
        };
        var apiKeyBox = new PasswordBox
        {
            Header = "API Key（仅本次运行）",
            Password = apiKey,
            PlaceholderText = "本地服务可留空",
        };
        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(enabledSwitch);
        panel.Children.Add(endpointBox);
        panel.Children.Add(modelBox);
        panel.Children.Add(apiKeyBox);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "AI 服务",
            Content = panel,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        aiSettings.Enabled = enabledSwitch.IsOn;
        aiSettings.Endpoint = endpointBox.Text.Trim();
        aiSettings.Model = modelBox.Text.Trim();
        apiKey = apiKeyBox.Password;
        await settingsStore.SaveAsync(aiSettings);
        UpdateAiMode();
        ShowStatus("AI 服务设置已更新", InfoBarSeverity.Success);
    }

    private async void OnWorkspaceSceneChanged(object? sender, EventArgs args)
    {
        UpdateSceneSummary();
        if (rendererBridge is null)
        {
            return;
        }

        var shouldFit = fitNextScene;
        fitNextScene = false;
        try
        {
            await rendererBridge.SetSceneAsync(workspace.Current, shouldFit);
        }
        catch (Exception exception)
        {
            ShowStatus(exception.Message, InfoBarSeverity.Error);
        }
    }

    private void OnRendererReady(object? sender, EventArgs args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            RendererLoadingOverlay.Visibility = Visibility.Collapsed;
            ViewModel.RendererStatus = "3D 渲染器已就绪";
        });
    }

    private void OnRendererFailed(object? sender, string message)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ViewModel.RendererStatus = "3D 渲染器异常";
            ShowStatus(message, InfoBarSeverity.Error);
        });
    }

    private void OnMcpHostFailed(object? sender, string message)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ViewModel.McpStatus = "MCP 工具服务异常";
            ShowStatus(message, InfoBarSeverity.Error);
        });
    }

    private async void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        if (rendererBridge is not null)
        {
            await rendererBridge.SetThemeAsync(GetRendererTheme());
        }
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ViewModel.Messages.Count > 0)
            {
                ChatList.ScrollIntoView(ViewModel.Messages[^1]);
            }
        });
    }

    private void SetBusy(bool isBusy)
    {
        ViewModel.IsBusy = isBusy;
        WorkspaceCommandBar.IsEnabled = !isBusy;
        SendButton.IsEnabled = !isBusy;
        PromptBox.IsEnabled = !isBusy;
    }

    private void ApplyWorkspaceLayout(double width)
    {
        var useNarrowLayout = width < 1000;
        var enteringNarrowLayout = useNarrowLayout && !narrowLayout;
        var leavingNarrowLayout = !useNarrowLayout && narrowLayout;
        narrowLayout = useNarrowLayout;

        if (useNarrowLayout)
        {
            ChatPaneColumn.Width = new GridLength(0);
            Grid.SetColumn(PreviewHost, 0);
            Grid.SetColumnSpan(PreviewHost, 2);

            Grid.SetColumn(ChatPaneHost, 0);
            Grid.SetColumnSpan(ChatPaneHost, 2);
            ChatPaneHost.Width = Math.Max(300, Math.Min(380, width - 24));
            ChatPaneHost.HorizontalAlignment = HorizontalAlignment.Left;
            Canvas.SetZIndex(ChatPaneHost, 2);
            if (enteringNarrowLayout)
            {
                ChatPaneHost.Visibility = Visibility.Collapsed;
            }

            return;
        }

        ChatPaneHost.Width = double.NaN;
        ChatPaneHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(ChatPaneHost, 0);
        Grid.SetColumnSpan(ChatPaneHost, 1);
        Canvas.SetZIndex(ChatPaneHost, 0);

        if (leavingNarrowLayout && !chatPaneManuallyClosed)
        {
            ChatPaneHost.Visibility = Visibility.Visible;
        }

        if (chatPaneManuallyClosed || ChatPaneHost.Visibility != Visibility.Visible)
        {
            ChatPaneColumn.Width = new GridLength(0);
            Grid.SetColumn(PreviewHost, 0);
            Grid.SetColumnSpan(PreviewHost, 2);
            return;
        }

        ChatPaneColumn.Width = new GridLength(380);
        Grid.SetColumn(PreviewHost, 1);
        Grid.SetColumnSpan(PreviewHost, 1);
        ChatPaneHost.Visibility = Visibility.Visible;
    }

    private void UpdateSceneSummary()
    {
        var count = workspace.Current.Parts.Count;
        var countText = $"{count} 个部件";
        CanvasSceneNameText.Text = workspace.Current.Name;
        CanvasPartCountText.Text = countText;
        SceneSummaryText.Text = $"{workspace.Current.Name} · {countText}";
        UndoButton.IsEnabled = workspace.CanUndo;
        RedoButton.IsEnabled = workspace.CanRedo;
    }

    private void UpdateAiMode()
    {
        ViewModel.AiMode = aiSettings.Enabled
            ? $"外部 AI Agent · {aiSettings.Model} · MCP"
            : "本地 MCP Agent";
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = severity;
        StatusInfoBar.IsOpen = true;
    }

    private string GetRendererTheme() => ActualTheme == ElementTheme.Dark ? "dark" : "light";

    private static void InitializePicker(object picker)
    {
        var windowHandle = WindowNative.GetWindowHandle(App.MainWindow);
        InitializeWithWindow.Initialize(picker, windowHandle);
    }

    private static string MakeSafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "FormaAI-Scene" : safe;
    }
}
