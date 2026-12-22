using System.Diagnostics;
using DockTray.App.Platform;
using DockTray.App.Tray;
using DockTray.Presentation.Flyout;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace DockTray.App.Flyout;

/// <summary>Tworzy okno przy pierwszym otwarciu, chowa je i niszczy po pięciu minutach nieużywania.</summary>
internal sealed class FlyoutController
{
    private static readonly TimeSpan s_keepAlive = TimeSpan.FromMinutes(5);

    // Kliknięcie ikony najpierw odbiera oknu aktywację (i je chowa), a dopiero potem przychodzi jako kliknięcie.
    private static readonly TimeSpan s_reopenGuard = TimeSpan.FromMilliseconds(300);

    private readonly FlyoutViewModel _viewModel;
    private readonly TrayIcon _tray;
    private readonly DispatcherQueue _ui;
    private readonly DispatcherQueueTimer _destroyTimer;
    private FlyoutWindow? _window;
    private long _hiddenAt;

    public FlyoutController(FlyoutViewModel viewModel, TrayIcon tray, DispatcherQueue ui)
    {
        _viewModel = viewModel;
        _tray = tray;
        _ui = ui;
        _destroyTimer = ui.CreateTimer();
        _destroyTimer.Interval = s_keepAlive;
        _destroyTimer.IsRepeating = false;
        _destroyTimer.Tick += (_, _) => DestroyWindow();
    }

    public void Toggle()
    {
        if (_viewModel.IsOpen)
        {
            Hide();
        }
        else if (_hiddenAt == 0 || Stopwatch.GetElapsedTime(_hiddenAt) > s_reopenGuard)
        {
            Show();
        }
    }

    public void Show()
    {
        if (_viewModel.IsOpen)
        {
            _window?.Activate();
            return;
        }

        var started = Stopwatch.GetTimestamp();
        var isCold = _window is null;
        _destroyTimer.Stop();
        if (_window is null)
        {
            _window = new FlyoutWindow(_viewModel);
            _window.Activated += OnActivated;
            _window.AppWindow.Closing += OnClosing;
        }

        _viewModel.OnOpened();
        _window.ShowAt(FlyoutPlacement.Find(_tray.GetBounds()), () =>
            App.Log($"Flyout otwarty w {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms ({(isCold ? "nowe okno" : "gotowe okno")})."));
    }

    public void Hide()
    {
        if (!_viewModel.IsOpen)
        {
            return;
        }

        _hiddenAt = Stopwatch.GetTimestamp();
        _window?.Hide();
        _viewModel.OnClosed();
        _destroyTimer.Start();
    }

    public void ApplyTheme() => _window?.ApplyTheme();

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            Hide();
        }
    }

    /// <summary>Alt+F4 ma schować flyout, a nie zniszczyć okno.</summary>
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        args.Cancel = true;
        Hide();
    }

    private void DestroyWindow()
    {
        if (_window is not null && !_viewModel.IsOpen)
        {
            _window.Activated -= OnActivated;
            _window.AppWindow.Closing -= OnClosing;
            _window.Destroy();
            _window = null;
            MemoryTrimmer.Trim(_ui);
        }
    }
}
