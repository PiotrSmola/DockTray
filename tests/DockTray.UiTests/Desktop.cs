using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;

namespace DockTray.UiTests;

/// <summary>Mysz, klawiatura i zrzuty ekranu.</summary>
internal static partial class Desktop
{
    private const uint Move = 0x0001;
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;
    private const uint KeyUp = 0x0002;
    private const uint Cloaked = 14;

    public static string ArtifactsDirectory { get; } =
        Directory.CreateDirectory(Environment.GetEnvironmentVariable("DOCKTRAY_ARTIFACTS") ?? Path.Combine(AppContext.BaseDirectory, "artifacts")).FullName;

    public static void Click(AutomationElement element, bool right = false)
    {
        MoveTo(element);
        Mouse(right ? RightDown : LeftDown);
        Mouse(right ? RightUp : LeftUp);
    }

    public static void ClickAt(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(50);
        Mouse(LeftDown);
        Mouse(LeftUp);
    }

    public static void MoveTo(AutomationElement element)
    {
        var bounds = element.Current.BoundingRectangle;
        Assert.False(bounds.IsEmpty, $"Element „{element.Current.Name}” jest poza ekranem.");

        // SetCursorPos tylko przestawia kursor. WinUI reaguje dopiero na ruch myszy, więc dokładamy dwa małe.
        SetCursorPos((int)(bounds.X + (bounds.Width / 2)) - 2, (int)(bounds.Y + (bounds.Height / 2)));
        Thread.Sleep(30);
        MouseEvent(Move, 1, 0, 0, 0);
        Thread.Sleep(30);
        MouseEvent(Move, 1, 0, 0, 0);
        Thread.Sleep(80);
    }

    public static void Press(params Keys[] keys)
    {
        foreach (var key in keys)
        {
            Keyboard((byte)key, 0, 0, 0);
        }

        foreach (var key in keys.Reverse())
        {
            Keyboard((byte)key, 0, KeyUp, 0);
        }

        Thread.Sleep(100);
    }

    /// <summary>Zrzut całego pulpitu albo podanego fragmentu.</summary>
    public static void Screenshot(string name, System.Windows.Rect? area = null)
    {
        var screen = SystemInformation.VirtualScreen;
        var bounds = area is { } a ? Rectangle.Intersect(screen, new Rectangle((int)a.X - 24, (int)a.Y - 24, (int)a.Width + 48, (int)a.Height + 48)) : screen;
        using var bitmap = new Bitmap(bounds.Width, bounds.Height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        bitmap.Save(Path.Combine(ArtifactsDirectory, name + ".png"), ImageFormat.Png);
    }

    /// <summary>Okna powiadomień są pominięte w zwykłym spisie okien; widać je tylko przez FindWindowEx.</summary>
    public static IEnumerable<nint> SystemWindows()
    {
        for (var window = FindWindowEx(0, 0, "Windows.UI.Core.CoreWindow", null); window != 0; window = FindWindowEx(0, window, "Windows.UI.Core.CoreWindow", null))
        {
            // Uśpione aplikacje mają ukryte okna, które nie odpowiadają na zapytania.
            if (IsWindowVisible(window) && DwmGetWindowAttribute(window, Cloaked, out var cloaked, sizeof(int)) == 0 && cloaked == 0)
            {
                yield return window;
            }
        }
    }

    private static void Mouse(uint flags)
    {
        MouseEvent(flags, 0, 0, 0, 0);
        Thread.Sleep(40);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll", EntryPoint = "mouse_event")]
    private static partial void MouseEvent(uint flags, int x, int y, uint data, nuint extra);

    [LibraryImport("user32.dll", EntryPoint = "keybd_event")]
    private static partial void Keyboard(byte key, byte scan, uint flags, nuint extra);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint FindWindow(string? className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out int processId);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint SendMessageTimeout(nint window, uint message, nint wParam, string lParam, uint flags, uint timeout, out nint result);
}
