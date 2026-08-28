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

    private RendererBridge? rendererBridge;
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
        }
        catch (Exception exception)
        {
            ViewModel.RendererStatus = "渲染器启动失败";
            ShowStatus(exception.Message, InfoBarSeverity.Error);
        }
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs args)
    {
        promptCancellation?.Cancel();
        promptCancellation?.Dispose();
        promptCancellation = null;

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
            var plan = await CreatePlanAsync(prompt, promptCancellation.Token);
            if (plan.Commands.Count == 0)
            {
                ViewModel.Messages.Add(new ChatMessage { Sender = "Forma AI", Body = plan.Message });
                return;
            }

            // Structural changes request a fresh camera fit; material-only edits preserve the user's view.
            fitNextScene = plan.Commands.Any(command => command.Tool is
                "scene.replace_template" or "scene.clear" or "model.add" or "model.remove");
            var execution = workspace.Apply(plan.Commands);
            if (!execution.Success)
            {
                throw new InvalidOperationException(execution.Error);
            }

            var activityText = execution.Activities.Count == 0
                ? string.Empty
                : $"\n\n已完成：{string.Join("；", execution.Activities)}";
            ViewModel.Messages.Add(new ChatMessage
            {
                Sender = "Forma AI",
                Body = $"{plan.Message}{activityText}",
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

    private async Task<PlanningResult> CreatePlanAsync(string prompt, CancellationToken cancellationToken)
    {
        if (!aiSettings.Enabled)
        {
            return await localPlanner.PlanAsync(prompt, workspace.Current, cancellationToken);
        }

        try
        {
            var remotePlanner = new CompatibleAiPlanner(httpClient, aiSettings, apiKey);
            return await remotePlanner.PlanAsync(prompt, workspace.Current, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A service outage should not block the local modeling workflow.
            ShowStatus($"外部 AI 暂不可用，已切换本地规划：{exception.Message}", InfoBarSeverity.Warning);
            return await localPlanner.PlanAsync(prompt, workspace.Current, cancellationToken);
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
            ? $"外部 AI · {aiSettings.Model}"
            : "本地规划";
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
