using System.Runtime.InteropServices;
using DockTray.App.Interop;
using DockTray.App.Platform;
using DockTray.Core.State;
using Microsoft.Extensions.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DockTray.App.Tray;

/// <summary>Ikona w obszarze powiadomień: stan, tooltip i powiadomienia.</summary>
internal sealed unsafe partial class TrayIcon : IDisposable
{
    private const uint Id = 1;

    // Po GUID Windows pamięta, czy użytkownik przypiął ikonę obok zegara.
    private static readonly Guid s_guid = new("6f1d1c56-6a5e-4a43-9d1e-0b6c5a0c7a11");

    private readonly MessageWindow _window;
    private readonly ILogger _logger;
    private readonly Dictionary<AggregateStatus, HICON> _icons = [];
    private AggregateStatus _status = AggregateStatus.EngineOff;
    private string _tooltip = "DockTray";
    private bool _useGuid = true;
    private bool _isLight = SystemTheme.IsLight;
    private int _iconSize;

    public TrayIcon(MessageWindow window, ILogger logger)
    {
        _logger = logger;
        _window = window;
        Add();
    }

    public void Update(AggregateStatus status, string tooltip)
    {
        _status = status;
        _tooltip = tooltip;
        Modify();
    }

    /// <summary>Po restarcie Eksploratora pasek jest nowy i ikony na nim nie ma.</summary>
    public void Restore()
    {
        Add();

        // Przy starcie razem z systemem paska jeszcze nie było, więc rozmiar ikony mógł być zgadnięty.
        RefreshAppearance();
    }

    /// <summary>Zmienił się motyw paska albo skalowanie.</summary>
    public void RefreshAppearance()
    {
        if (_isLight != SystemTheme.IsLight || _iconSize != GetIconSize())
        {
            _isLight = SystemTheme.IsLight;
            FreeIcons();
            Modify();
        }
    }

    /// <summary>Windows 11 pokazuje je jako zwykłe powiadomienie z nazwą i ikoną aplikacji.</summary>
    public void Notify(string title, string text)
    {
        var data = CreateData(NOTIFY_ICON_DATA_FLAGS.NIF_INFO);
        data.szInfoTitle = Trim(title, 63);
        data.szInfo = Trim(text, 255);
        data.dwInfoFlags = NOTIFY_ICON_INFOTIP_FLAGS.NIIF_WARNING;
        if (PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data))
        {
            _logger.LogInformation("Powiadomienie: {Title}", title);
        }
        else
        {
            _logger.LogWarning("System odrzucił powiadomienie.");
        }
    }

    /// <summary>Położenie ikony w pikselach ekranu; <c>null</c>, gdy jest schowana.</summary>
    public RECT? GetBounds()
    {
        var identifier = new NOTIFYICONIDENTIFIER { cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER) };
        if (_useGuid)
        {
            identifier.guidItem = s_guid;
        }
        else
        {
            identifier.hWnd = _window.Handle;
            identifier.uID = Id;
        }

        return PInvoke.Shell_NotifyIconGetRect(in identifier, out var bounds).Succeeded ? bounds : null;
    }

    public void Dispose()
    {
        var data = CreateData(0);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in data);
        FreeIcons();
    }

    private void Add()
    {
        if (TryAdd())
        {
            return;
        }

        // GUID jest związany ze ścieżką pliku exe. Po przeniesieniu aplikacji rejestracja się nie udaje
        // i zostaje zwykły identyfikator.
        _useGuid = !_useGuid;
        if (!TryAdd())
        {
            App.Log("Nie udało się dodać ikony w zasobniku.");
        }
    }

    private bool TryAdd()
    {
        // Po awarii poprzedniej instancji ikona z tym samym GUID może jeszcze wisieć na pasku.
        var old = CreateData(0);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in old);

        var data = CreateData(NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP | NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE);
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in data))
        {
            return false;
        }

        data.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        return PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in data);
    }

    private void Modify()
    {
        var data = CreateData(NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data);
    }

    private NOTIFYICONDATAW CreateData(NOTIFY_ICON_DATA_FLAGS flags)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _window.Handle,
            uID = Id,
            uFlags = flags,
            uCallbackMessage = MessageWindow.TrayMessage,
        };

        if (_useGuid)
        {
            data.uFlags |= NOTIFY_ICON_DATA_FLAGS.NIF_GUID;
            data.guidItem = s_guid;
        }

        if (flags.HasFlag(NOTIFY_ICON_DATA_FLAGS.NIF_ICON))
        {
            data.hIcon = GetIcon(_status);
        }

        if (flags.HasFlag(NOTIFY_ICON_DATA_FLAGS.NIF_TIP))
        {
            data.szTip = Trim(_tooltip, 127);
        }

        return data;
    }

    private HICON GetIcon(AggregateStatus status)
    {
        if (_icons.TryGetValue(status, out var icon))
        {
            return icon;
        }

        _iconSize = GetIconSize();
        var name = status switch
        {
            AggregateStatus.Idle => "idle",
            AggregateStatus.Running => "running",
            AggregateStatus.Partial => "partial",
            AggregateStatus.Problem => "problem",
            _ => "off",
        };
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Tray", $"{name}-{(_isLight ? "light" : "dark")}.ico");
        fixed (char* file = path)
        {
            icon = new HICON(PInvoke.LoadImage(HINSTANCE.Null, file, GDI_IMAGE_TYPE.IMAGE_ICON, _iconSize, _iconSize, IMAGE_FLAGS.LR_LOADFROMFILE).Value);
        }

        if (icon.IsNull)
        {
            App.Log($"Nie udało się wczytać ikony {path} (błąd {Marshal.GetLastPInvokeError()}).");
        }

        return _icons[status] = icon;
    }

    private void FreeIcons()
    {
        foreach (var icon in _icons.Values)
        {
            PInvoke.DestroyIcon(icon);
        }

        _icons.Clear();
    }

    private static int GetIconSize()
    {
        var taskbar = PInvoke.FindWindow("Shell_TrayWnd", null);
        var dpi = taskbar.IsNull ? 96 : PInvoke.GetDpiForWindow(taskbar);
        return PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi);
    }

    private static string Trim(string text, int length) => text.Length <= length ? text : string.Concat(text.AsSpan(0, length - 1), "…");
}
