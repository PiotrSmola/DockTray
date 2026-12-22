using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DockTray.App.Interop;

/// <summary>
/// Niewidoczne okno odbierające komunikaty ikony, skrótu i systemu. To zwykłe okno, a nie message-only,
/// bo do message-only nie docierają komunikaty rozgłaszane: TaskbarCreated, WM_SETTINGCHANGE i WM_POWERBROADCAST.
/// </summary>
internal sealed unsafe partial class MessageWindow : IDisposable
{
    public const uint TrayMessage = PInvoke.WM_APP + 1;
    public const uint ActivateMessage = PInvoke.WM_APP + 2;

    /// <summary>Wybór ikony klawiaturą. W metadanych Win32 to makro (NIN_SELECT | NINF_KEY), więc CsWin32 go nie zna.</summary>
    public const uint KeySelect = PInvoke.NIN_SELECT + 1;

    private const string ClassName = "DockTray.MessageWindow";

    private static MessageWindow? s_current;

    public MessageWindow()
    {
        s_current = this;
        var instance = PInvoke.GetModuleHandle((PCWSTR)null);
        fixed (char* className = ClassName)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WindowProc,
                hInstance = instance,
                lpszClassName = className,
            };
            PInvoke.RegisterClassEx(in windowClass);
            Handle = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, className, className, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, HWND.Null, HMENU.Null, instance, null);
        }

        if (Handle.IsNull)
        {
            throw new InvalidOperationException($"Nie udało się utworzyć okna komunikatów (błąd {Marshal.GetLastPInvokeError()}).");
        }
    }

    /// <summary>Numer komunikatu, wParam i lParam. Wywoływane na wątku interfejsu.</summary>
    public event Action<uint, nuint, nint>? MessageReceived;

    public HWND Handle { get; }

    /// <summary>Prosi działającą już instancję o pokazanie flyoutu. <c>false</c>, gdy jej okna nie ma.</summary>
    public static bool ActivateRunningInstance()
    {
        var window = PInvoke.FindWindow(ClassName, null);
        if (window.IsNull)
        {
            return false;
        }

        // Bez tego tamten proces nie mógłby wysunąć swojego okna na wierzch.
        uint processId;
        _ = PInvoke.GetWindowThreadProcessId(window, &processId);
        PInvoke.AllowSetForegroundWindow(processId);
        return PInvoke.PostMessage(window, ActivateMessage, default, default);
    }

    public void Dispose()
    {
        MessageReceived = null;
        PInvoke.DestroyWindow(Handle);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            s_current?.MessageReceived?.Invoke(message, wParam.Value, lParam.Value);
        }
        catch (Exception ex)
        {
            // Wyjątek nie może przejść przez kod natywny – zakończyłby proces.
            App.LogUnhandled(ex, "okno komunikatów");
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
