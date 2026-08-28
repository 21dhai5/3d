using System.Collections.Concurrent;
using System.Text.Json;
using FormaAI.Models;
using Microsoft.Web.WebView2.Core;
using Microsoft.UI.Xaml.Controls;

namespace FormaAI.Services;

public sealed class RendererBridge : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebView2 webView;
    private readonly TaskCompletionSource readySource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<byte[]>> exportRequests = new();
    private bool disposed;

    public RendererBridge(WebView2 webView)
    {
        this.webView = webView;
    }

    public event EventHandler? Ready;

    public event EventHandler<string>? Failed;

    public async Task InitializeAsync()
    {
        await webView.EnsureCoreWebView2Async();
        var rendererFolder = Path.Combine(AppContext.BaseDirectory, "Assets", "Renderer");
        if (!Directory.Exists(rendererFolder))
        {
            throw new DirectoryNotFoundException($"找不到 3D 渲染资源：{rendererFolder}");
        }

        // A virtual HTTPS host serves the bundled renderer without runtime network access.
        webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "forma.local",
            rendererFolder,
            CoreWebView2HostResourceAccessKind.Allow);
        webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
        webView.NavigationCompleted += OnNavigationCompleted;
        await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            """
            window.addEventListener('error', event => {
                const source = event.target?.src ?? event.filename ?? '';
                window.chrome.webview.postMessage({
                    type: 'rendererError',
                    message: `${event.message || '资源加载失败'} ${source}`.trim()
                });
            }, true);
            window.addEventListener('unhandledrejection', event => {
                window.chrome.webview.postMessage({
                    type: 'rendererError',
                    message: event.reason?.message ?? String(event.reason)
                });
            });
            """);
        webView.Source = new Uri("https://forma.local/index.html");
    }

    public async Task SetSceneAsync(SceneDocument scene, bool fitCamera)
    {
        await WaitUntilReadyAsync();
        Post(new { type = "setScene", scene, fitCamera });
    }

    public async Task FitCameraAsync()
    {
        await WaitUntilReadyAsync();
        Post(new { type = "fitCamera" });
    }

    public async Task SetThemeAsync(string theme)
    {
        await WaitUntilReadyAsync();
        Post(new { type = "setTheme", theme });
    }

    public async Task<byte[]> ExportGlbAsync(CancellationToken cancellationToken)
    {
        await WaitUntilReadyAsync();
        var requestId = Guid.NewGuid().ToString("N");
        var source = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!exportRequests.TryAdd(requestId, source))
        {
            throw new InvalidOperationException("无法创建导出请求。");
        }

        Post(new { type = "exportGlb", requestId });
        try
        {
            return await source.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
        finally
        {
            exportRequests.TryRemove(requestId, out _);
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        if (webView.CoreWebView2 is not null)
        {
            webView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
        }

        webView.NavigationCompleted -= OnNavigationCompleted;
        foreach (var request in exportRequests.Values)
        {
            request.TrySetCanceled();
        }

        exportRequests.Clear();
    }

    private async Task WaitUntilReadyAsync()
    {
        await readySource.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    private void Post(object message)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        webView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void OnNavigationCompleted(WebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (!args.IsSuccess)
        {
            var message = $"3D 页面加载失败：{args.WebErrorStatus}";
            readySource.TrySetException(new InvalidOperationException(message));
            Failed?.Invoke(this, message);
        }
    }

    private void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            using var document = JsonDocument.Parse(args.WebMessageAsJson);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var typeElement))
            {
                return;
            }

            var type = typeElement.GetString();
            if (type == "rendererReady")
            {
                readySource.TrySetResult();
                Ready?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (type == "rendererError")
            {
                var message = root.TryGetProperty("message", out var messageElement)
                    ? messageElement.GetString() ?? "3D 渲染器发生未知错误。"
                    : "3D 渲染器发生未知错误。";
                Failed?.Invoke(this, message);
                return;
            }

            if (type == "glbExport")
            {
                CompleteExport(root);
            }
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            Failed?.Invoke(this, $"无法读取渲染器消息：{exception.Message}");
        }
    }

    private void CompleteExport(JsonElement root)
    {
        var requestId = root.GetProperty("requestId").GetString();
        if (requestId is null || !exportRequests.TryGetValue(requestId, out var source))
        {
            return;
        }

        if (root.TryGetProperty("error", out var errorElement))
        {
            source.TrySetException(new InvalidOperationException(
                errorElement.GetString() ?? "GLB 导出失败。"));
            return;
        }

        var data = root.GetProperty("data").GetString()
            ?? throw new FormatException("GLB 导出数据为空。");
        source.TrySetResult(Convert.FromBase64String(data));
    }
}
