using System.Diagnostics;
using System.Runtime.InteropServices;
using DockTray.App.Flyout;
using DockTray.App.Interop;
using DockTray.App.Platform;
using DockTray.App.Tray;
using DockTray.Core.Engine;
using DockTray.Core.Settings;
using DockTray.Presentation;
using DockTray.Presentation.Flyout;
using DockTray.Presentation.Localization;
using DockTray.Presentation.Platform;
using DockTray.Presentation.Updates;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace DockTray.App;

/// <summary>Spina ikonę, flyout i logikę oraz dostarcza jej funkcje systemu Windows.</summary>
internal sealed class TrayApplication : IPlatformServices
{
    private const int HotkeyId = 1;

    private static readonly TimeSpan s_keySelectRepeat = TimeSpan.FromMilliseconds(300);
    private static readonly uint s_taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");

    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();
    private readonly ILogger _logger;
    private readonly MessageWindow _window;
    private readonly TrayIcon _tray;
    private readonly DockTrayHost _host;
    private readonly FlyoutController _flyout;
    private readonly ProcessRunner _processes;
    private long _lastKeySelect;
    private bool _isExiting;

    public TrayApplication(IUpdateService updates, ILogger logger)
    {
        _logger = logger;
        _processes = new ProcessRunner(logger);
        NativeMenuTheme.FollowSystem();
        _window = new MessageWindow();
        _window.MessageReceived += OnMessage;
        _tray = new TrayIcon(_window, logger);
        _host = new DockTrayHost(this, updates, logger);
        _flyout = new FlyoutController(_host.Flyout, _tray, _ui);
        _host.Flyout.TrayChanged += UpdateTray;
        UpdateTray();
    }

    public Texts Texts => _host.Flyout.T;

    public bool SupportsGlobalHotkey => true;

    public void Start() => _host.Start();

    public void Post(Action action) => _ui.TryEnqueue(() => action());

    public void ShowFlyout() => _flyout.Show();

    public void HideFlyout() => _flyout.Hide();

    public void Notify(string title, string text) => _tray.Notify(title, text);

    public void OpenUrl(string url) => OpenInShell(url);

    public void OpenFolder(string path) => OpenInShell(path);

    public void ShowLogs(string containerName)
    {
        // Przez cmd /k, bo dla zatrzymanego kontenera docker logs od razu się kończy, a terminal zamknąłby się razem z nim.
        string[] docker = ["cmd.exe", "/k", "docker", "logs", "--follow", "--tail", "500", containerName];
        if (!_processes.Launch("wt.exe", docker))
        {
            _processes.Launch(docker[0], docker[1..]);
        }
    }

    public void CopyText(string text)
    {
        var data = new DataPackage();
        data.SetText(text);
        try
        {
            Clipboard.SetContent(data);
            Clipboard.Flush();
        }
        catch (COMException ex)
        {
            // Schowek bywa chwilowo zajęty przez inny program.
            _logger.LogWarning("Nie udało się skopiować tekstu: {Message}", ex.Message);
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

    public bool RegisterHotkey(HotkeyGesture gesture)
    {
        PInvoke.UnregisterHotKey(_window.Handle, HotkeyId);
        var modifiers = HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        modifiers |= gesture.Modifiers.HasFlag(HotkeyModifiers.Win) ? HOT_KEY_MODIFIERS.MOD_WIN : 0;
        modifiers |= gesture.Modifiers.HasFlag(HotkeyModifiers.Control) ? HOT_KEY_MODIFIERS.MOD_CONTROL : 0;
        modifiers |= gesture.Modifiers.HasFlag(HotkeyModifiers.Alt) ? HOT_KEY_MODIFIERS.MOD_ALT : 0;
        modifiers |= gesture.Modifiers.HasFlag(HotkeyModifiers.Shift) ? HOT_KEY_MODIFIERS.MOD_SHIFT : 0;
        return PInvoke.RegisterHotKey(_window.Handle, HotkeyId, modifiers, (uint)gesture.VirtualKey);
    }

    public async void Exit()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _flyout.Hide();
        _tray.Dispose();
        _window.Dispose();
        try
        {
            await _host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("Zamykanie połączenia z Dockerem trwało zbyt długo.");
        }

        Application.Current.Exit();
    }

    private void UpdateTray() => _tray.Update(_host.Flyout.TrayStatus, _host.Flyout.TrayTooltip);

    private void OpenInShell(string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning("Nie udało się otworzyć {Target}: {Message}", target, ex.Message);
        }
    }

    private void OnMessage(uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case MessageWindow.TrayMessage:
                OnTrayMessage((uint)(lParam & 0xFFFF), (short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF));
                break;
            case MessageWindow.ActivateMessage:
                _flyout.Show();
                break;
            case PInvoke.WM_HOTKEY:
                OnHotkey();
                break;
            case PInvoke.WM_SETTINGCHANGE or PInvoke.WM_DISPLAYCHANGE:
                // Zmiana motywu przychodzi jako seria komunikatów; odświeżenie bez zmian nic nie kosztuje.
                NativeMenuTheme.FollowSystem();
                _tray.RefreshAppearance();
                _flyout.ApplyTheme();
                break;
            case PInvoke.WM_POWERBROADCAST when wParam == PInvoke.PBT_APMRESUMEAUTOMATIC:
                _host.Store.Reconnect();
                break;
            default:
                if (message == s_taskbarCreated)
                {
                    _tray.Restore();
                }

                break;
        }
    }

    private void OnTrayMessage(uint notification, int x, int y)
    {
        switch (notification)
        {
            case PInvoke.NIN_SELECT:
                _flyout.Toggle();
                break;
            case MessageWindow.KeySelect when _lastKeySelect == 0 || Stopwatch.GetElapsedTime(_lastKeySelect) > s_keySelectRepeat:
                // Po naciśnięciu Enter Windows potrafi przysłać ten komunikat dwa razy.
                _lastKeySelect = Stopwatch.GetTimestamp();
                _flyout.Toggle();
                break;
            case PInvoke.NIN_BALLOONUSERCLICK:
                _flyout.Show();
                break;
            case PInvoke.WM_CONTEXTMENU:
                _flyout.Hide();
                if (TrayMenu.Show(_window.Handle, _host.Flyout.TrayMenu, x, y) is { } command)
                {
                    _host.Flyout.Execute(command);
                }

                break;
        }
    }

    private void OnHotkey()
    {
        var settings = _host.Flyout.Settings;
        if (settings.IsCapturingHotkey)
        {
            // System oddał nam obecny skrót zamiast klawiszy, więc użytkownik właśnie wybrał go ponownie.
            settings.OnHotkeyPressed(HotkeyGesture.Parse(_host.Settings.Current.Hotkey));
        }
        else
        {
            _flyout.Toggle();
        }
    }
}
