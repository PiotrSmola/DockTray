using DockTray.App.Platform;
using DockTray.Presentation;
using DockTray.Presentation.Localization;
using DockTray.Presentation.Updates;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace DockTray.App;

public sealed partial class App : Application
{
    private static readonly ILogger s_logger = DockTrayHost.CreateLogger();

    private static TrayApplication? s_application;

    public App()
    {
        InitializeComponent();

        // Aplikacja żyje w zasobniku, także wtedy, gdy nie ma żadnego okna.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;

        UnhandledException += (_, e) =>
        {
            e.Handled = true;
            LogUnhandled(e.Exception, "interfejs");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogUnhandled(e.ExceptionObject as Exception, "wątek w tle");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            LogUnhandled(e.Exception, "zadanie w tle");
        };
    }

    internal static Texts Texts => s_application?.Texts ?? Texts.English;

    internal static void Log(string message) => s_logger.LogInformation("{Message}", message);

    internal static void LogUnhandled(Exception? exception, string source) => s_logger.LogError(exception, "Nieobsłużony wyjątek: {Source}", source);

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        s_application = new TrayApplication(new UnsupportedUpdateService(), s_logger);
        s_application.Start();

        // Uruchomienie z menu Start ma coś pokazać; przy starcie z Windows zostaje sama ikona.
        if (!Environment.GetCommandLineArgs().Contains(Autostart.BackgroundArgument))
        {
            s_application.ShowFlyout();
        }
    }
}
