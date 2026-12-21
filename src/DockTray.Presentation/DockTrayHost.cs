using DockTray.Core.Diagnostics;
using DockTray.Core.Docker;
using DockTray.Core.Engine;
using DockTray.Core.Settings;
using DockTray.Core.State;
using DockTray.Presentation.Flyout;
using DockTray.Presentation.Platform;
using DockTray.Presentation.Updates;
using Microsoft.Extensions.Logging;

namespace DockTray.Presentation;

/// <summary>Składa zależności ręcznie, bez kontenera DI. Wspólne dla aplikacji na każdym systemie.</summary>
public sealed class DockTrayHost : IAsyncDisposable
{
    private readonly DockerApiClient _client;
    private readonly IPlatformServices _platform;

    public DockTrayHost(IPlatformServices platform, IUpdateService updates, ILogger logger)
    {
        _platform = platform;
        Logger = logger;

        var endpoint = DockerEndpoint.FromEnvironment();
        Settings = new SettingsStore(AppPaths.SettingsFile, logger);
        _client = new DockerApiClient(endpoint);
        Store = new ContainerStore(_client, logger) { StopTimeoutSeconds = Settings.Current.StopTimeoutSeconds };
        Settings.Changed += s => Store.StopTimeoutSeconds = s.StopTimeoutSeconds;
        Engine = new EngineController(Store, CreateEnginePlatform(new ProcessRunner(logger), endpoint.IsCustom), logger);
        Updates = new UpdateCoordinator(updates, Settings, logger);
        Flyout = new FlyoutViewModel(Store, Engine, Settings, Updates, platform, endpoint.IsCustom);
    }

    public ILogger Logger { get; }

    public SettingsStore Settings { get; }

    public ContainerStore Store { get; }

    public EngineController Engine { get; }

    public UpdateCoordinator Updates { get; }

    public FlyoutViewModel Flyout { get; }

    public static ILogger CreateLogger() => new FileLogger(
        AppPaths.LogDirectory,
        Environment.GetEnvironmentVariable("DOCKTRAY_LOG") == "debug" ? LogLevel.Debug : LogLevel.Information);

    /// <summary>Uruchamia pracę w tle. Wywoływane, gdy ikona i okno są już gotowe.</summary>
    public void Start()
    {
        var settings = Settings.Current;
        Logger.LogInformation("DockTray {Version} startuje.", Updates.CurrentVersion);

        Store.Start();
        Updates.Start();

        // Ścieżka programu mogła się zmienić od ostatniego razu, więc wpis odświeżamy przy każdym starcie.
        _platform.SetAutostart(settings.Autostart);

        if (_platform.SupportsGlobalHotkey
            && HotkeyGesture.Parse(settings.Hotkey) is { } gesture
            && !_platform.RegisterHotkey(gesture))
        {
            Logger.LogWarning("Skrót {Hotkey} jest zajęty.", settings.Hotkey);
            Flyout.Settings.ReportHotkeyTaken();
        }

        if (settings.StartEngineOnLaunch && Engine.Platform.CanControlEngine)
        {
            _ = StartEngineAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        Flyout.Dispose();
        Updates.Dispose();
        await Store.DisposeAsync().ConfigureAwait(false);
        _client.Dispose();
    }

    private async Task StartEngineAsync()
    {
        // Najpierw sprawdzamy, czy silnik już nie działa – pierwsza próba połączenia trwa ułamek sekundy.
        await Store.WaitUntilAsync(s => s.Engine != EngineState.Unknown, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await Engine.StartAsync().ConfigureAwait(false);
    }

    private static IEnginePlatform CreateEnginePlatform(IProcessRunner processes, bool customEndpoint)
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsEnginePlatform(processes, customEndpoint);
        }

        return OperatingSystem.IsMacOS()
            ? new MacEnginePlatform(processes, customEndpoint)
            : new LinuxEnginePlatform(processes, customEndpoint);
    }
}
