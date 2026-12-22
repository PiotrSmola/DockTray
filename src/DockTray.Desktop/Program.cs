using Avalonia;
using Avalonia.Controls;
using DockTray.Desktop.Platform;
using Velopack;

namespace DockTray.Desktop;

internal static class Program
{
    public const string BackgroundArgument = "--background";

    [STAThread]
    public static int Main(string[] args)
    {
        VelopackApp.Build().Run();

        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            // Działająca kopia właśnie dostała polecenie pokazania flyoutu.
            return 0;
        }

        App.Instance = instance;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new MacOSPlatformOptions { ShowInDock = false })

        // Okno jest małe i rzadko się zmienia, a sam sterownik OpenGL zajmuje więcej pamięci niż reszta programu.
        .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
}
