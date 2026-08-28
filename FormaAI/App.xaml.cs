using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.Graphics;

namespace FormaAI;

public partial class App : Application
{
    public static Window MainWindow { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MainWindow = new Window
        {
            Title = "Forma AI",
            ExtendsContentIntoTitleBar = false,
            SystemBackdrop = new MicaBackdrop(),
        };

        var rootFrame = new Frame();
        rootFrame.NavigationFailed += OnNavigationFailed;
        MainWindow.Content = rootFrame;

        var displayArea = DisplayArea.GetFromWindowId(MainWindow.AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;
        var width = Math.Min(1600, workArea.Width - 48);
        var height = Math.Min(960, workArea.Height - 48);
        var bounds = new RectInt32(
            workArea.X + ((workArea.Width - width) / 2),
            workArea.Y + ((workArea.Height - height) / 2),
            width,
            height);
        MainWindow.AppWindow.MoveAndResize(bounds);

        // The app has one document-first workspace, hosted in a normal WinUI frame.
        rootFrame.Navigate(typeof(MainPage), args.Arguments);
        MainWindow.Activate();
    }

    private static void OnNavigationFailed(object sender, NavigationFailedEventArgs args)
    {
        throw new InvalidOperationException($"无法打开页面：{args.SourcePageType.FullName}");
    }
}
