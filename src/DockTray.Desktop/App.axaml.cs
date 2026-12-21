using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using DockTray.Core.Engine;
using DockTray.Core.Settings;
using DockTray.Core.State;
using DockTray.Desktop.Flyout;
using DockTray.Desktop.Platform;
using DockTray.Presentation;
using DockTray.Presentation.Flyout;
using DockTray.Presentation.Platform;
using DockTray.Presentation.Updates;
using Microsoft.Extensions.Logging;

namespace DockTray.Desktop;

/// <summary>Spina ikonę, okno i wspólną logikę oraz dostarcza jej funkcje macOS i Linuksa.</summary>
public sealed partial class App : Application, IPlatformServices
{
    private static readonly TimeSpan s_reopenGuard = TimeSpan.FromMilliseconds(300);

    private readonly ILogger _logger = DockTrayHost.CreateLogger();
    private readonly TrayIcon _tray = new();
    private readonly NativeMenu _menu = [];
    private SystemCommands _system = null!;
    private DockTrayHost _host = null!;
    private FlyoutWindow? _window;
    private IReadOnlyList<TrayMenuItem> _menuItems = [];
    private (AggregateStatus Status, string Variant)? _icon;
    private long _hiddenAt;

    internal static SingleInstance? Instance { get; set; }

    public bool SupportsGlobalHotkey => false;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            _logger.LogError(e.Exception, "Nieobsłużony wyjątek: interfejs");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            _logger.LogError(e.Exception, "Nieobsłużony wyjątek: zadanie w tle");
        };

        _system = new SystemCommands(new ProcessRunner(_logger));
        _host = new DockTrayHost(this, new UnsupportedUpdateService(), _logger);

        // Na macOS kliknięcie ikony zawsze otwiera menu, dlatego jest w nim też pozycja otwierająca flyout.
        _tray.Menu = _menu;
        _tray.Clicked += (_, _) => Toggle();
        MacOSProperties.SetIsTemplateIcon(_tray, true);
        TrayIcon.SetIcons(this, [_tray]);
        _host.Flyout.TrayChanged += UpdateTray;
        ActualThemeVariantChanged += (_, _) => UpdateTray();
        UpdateTray();

        if (Instance is { } instance)
        {
            instance.Activated += () => Post(ShowFlyout);
            instance.Listen();
        }

        _host.Start();
        if (desktop.Args?.Contains(Program.BackgroundArgument) != true)
        {
            ShowFlyout();
        }
    }

    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    public void ShowFlyout()
    {
        if (_host.Flyout.IsOpen)
        {
            _window?.Activate();
            return;
        }

        if (_window is null)
        {
            _window = new FlyoutWindow(_host.Flyout);
            _window.Deactivated += (_, _) => HideFlyout();
            _window.Closing += (_, e) =>
            {
                // Alt+F4 ma schować flyout, a nie zniszczyć okno.
                if (e.CloseReason == WindowCloseReason.WindowClosing)
                {
                    e.Cancel = true;
                    HideFlyout();
                }
            };
        }

        _host.Flyout.OnOpened();
        _window.Open();
    }

    public void HideFlyout()
    {
        if (_host.Flyout.IsOpen)
        {
            _hiddenAt = Stopwatch.GetTimestamp();
            _window?.Hide();
            _host.Flyout.OnClosed();
        }
    }

    public void OpenUrl(string url) => _system.Open(url);

    public void OpenFolder(string path) => _system.Open(path);

    public void ShowLogs(string containerName) => _system.ShowLogs(containerName);

    public void Notify(string title, string text) => _system.Notify(title, text);

    public async void CopyText(string text)
    {
        if (_window?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public void SetAutostart(bool enabled)
    {
        try
        {
            Autostart.Set(enabled);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _logger.LogWarning("Nie udało się zapisać autostartu: {Message}", ex.Message);
        }
    }

    public bool RegisterHotkey(HotkeyGesture gesture) => false;

    public async void Exit()
    {
        HideFlyout();
        _tray.IsVisible = false;
        try
        {
            await _host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("Zamykanie połączenia z Dockerem trwało zbyt długo.");
        }

        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    private void Toggle()
    {
        if (_host.Flyout.IsOpen)
        {
            HideFlyout();
        }
        else if (_hiddenAt == 0 || Stopwatch.GetElapsedTime(_hiddenAt) > s_reopenGuard)
        {
            ShowFlyout();
        }
    }

    private void UpdateTray()
    {
        _tray.ToolTipText = _host.Flyout.TrayTooltip;

        var icon = (_host.Flyout.TrayStatus, GetIconVariant());
        if (_icon != icon)
        {
            _icon = icon;
            var name = icon.TrayStatus switch
            {
                AggregateStatus.Idle => "idle",
                AggregateStatus.Running => "running",
                AggregateStatus.Partial => "partial",
                AggregateStatus.Problem => "problem",
                _ => "off",
            };
            _tray.Icon = new WindowIcon(AssetLoader.Open(new Uri($"avares://DockTray/Assets/Tray/{name}-{icon.Item2}.png")));
        }

        // Podmiana pozycji zamyka otwarte menu, więc robimy ją tylko przy prawdziwej zmianie.
        var items = _host.Flyout.TrayMenu;
        if (!_menuItems.SequenceEqual(items))
        {
            _menuItems = [.. items];
            _menu.Items.Clear();
            foreach (var entry in items)
            {
                if (entry.Command == TrayCommand.Separator)
                {
                    _menu.Items.Add(new NativeMenuItemSeparator());
                    continue;
                }

                var item = new NativeMenuItem(entry.Label) { IsEnabled = entry.IsEnabled };
                item.Click += (_, _) => _host.Flyout.Execute(entry.Command);
                _menu.Items.Add(item);
            }
        }
    }

    private string GetIconVariant()
    {
        if (OperatingSystem.IsMacOS())
        {
            return "mac";
        }

        // Górny pasek GNOME jest ciemny także w jasnym motywie.
        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "";
        return ActualThemeVariant == ThemeVariant.Light && !desktop.Contains("GNOME", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
    }
}
