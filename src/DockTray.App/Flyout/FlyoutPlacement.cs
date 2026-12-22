using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.Shell;

namespace DockTray.App.Flyout;

internal enum TaskbarEdge
{
    Bottom,
    Top,
    Left,
    Right,
}

/// <summary>Miejsce na flyout: obszar roboczy monitora z ikoną, krawędź paska i skala. Liczone przy każdym otwarciu.</summary>
/// <param name="Area">Obszar roboczy w pikselach, bez paska zadań (także tego, który się chowa).</param>
internal sealed record FlyoutPlacement(RectInt32 Area, TaskbarEdge Edge, double Scale)
{
    private const double Gap = 12;
    private const double MaxHeightShare = 0.7;

    /// <summary>Największa wysokość flyoutu w jednostkach niezależnych od skali.</summary>
    public double MaxHeight => Math.Min(Area.Height * MaxHeightShare, Area.Height - (2 * Gap * Scale)) / Scale;

    public static unsafe FlyoutPlacement Find(RECT? icon)
    {
        var taskbar = new APPBARDATA { cbSize = (uint)sizeof(APPBARDATA) };
        var hasTaskbar = PInvoke.SHAppBarMessage(PInvoke.ABM_GETTASKBARPOS, ref taskbar) != 0;
        var edge = !hasTaskbar ? TaskbarEdge.Bottom : taskbar.uEdge switch
        {
            PInvoke.ABE_TOP => TaskbarEdge.Top,
            PInvoke.ABE_LEFT => TaskbarEdge.Left,
            PInvoke.ABE_RIGHT => TaskbarEdge.Right,
            _ => TaskbarEdge.Bottom,
        };

        var anchor = icon ?? (hasTaskbar ? taskbar.rc : default);
        var monitor = PInvoke.MonitorFromRect(in anchor, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, ref info);
        var scale = PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpi, out _).Succeeded ? dpi / 96.0 : 1.0;

        var area = info.rcWork;
        if (hasTaskbar && ((uint)PInvoke.SHAppBarMessage(PInvoke.ABM_GETSTATE, ref taskbar) & PInvoke.ABS_AUTOHIDE) != 0)
        {
            // Chowany pasek nie zmniejsza obszaru roboczego, a przy otwartym flyoucie jest widoczny.
            area = Exclude(area, taskbar.rc, edge);
        }

        return new FlyoutPlacement(new RectInt32(area.left, area.top, area.right - area.left, area.bottom - area.top), edge, scale);
    }

    /// <summary>Prostokąt okna przy rogu z zasobnikiem. Wymiary w jednostkach niezależnych od skali.</summary>
    public RectInt32 GetBounds(double width, double height)
    {
        var w = (int)Math.Round(width * Scale);
        var h = (int)Math.Round(Math.Min(height, MaxHeight) * Scale);
        var gap = (int)Math.Round(Gap * Scale);
        var x = Edge == TaskbarEdge.Left ? Area.X + gap : Area.X + Area.Width - w - gap;
        var y = Edge == TaskbarEdge.Top ? Area.Y + gap : Area.Y + Area.Height - h - gap;
        return new RectInt32(x, y, w, h);
    }

    private static RECT Exclude(RECT area, RECT taskbar, TaskbarEdge edge)
    {
        switch (edge)
        {
            case TaskbarEdge.Top:
                area.top += taskbar.bottom - taskbar.top;
                break;
            case TaskbarEdge.Left:
                area.left += taskbar.right - taskbar.left;
                break;
            case TaskbarEdge.Right:
                area.right -= taskbar.right - taskbar.left;
                break;
            default:
                area.bottom -= taskbar.bottom - taskbar.top;
                break;
        }

        return area;
    }
}
