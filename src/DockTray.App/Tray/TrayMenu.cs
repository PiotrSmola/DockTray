using DockTray.Presentation.Flyout;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DockTray.App.Tray;

/// <summary>Natywne menu pod prawym przyciskiem. Otwiera się od razu, bez ładowania okna flyoutu.</summary>
internal static unsafe class TrayMenu
{
    /// <summary>Pokazuje menu i czeka na wybór. <c>null</c> = menu zamknięte bez wyboru.</summary>
    public static TrayCommand? Show(HWND owner, IReadOnlyList<TrayMenuItem> items, int x, int y)
    {
        var menu = PInvoke.CreatePopupMenu();
        try
        {
            foreach (var item in items)
            {
                if (item.Command == TrayCommand.Separator)
                {
                    PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default);
                    continue;
                }

                // Tekst po tabulatorze system wyrównuje do prawej, tak jak skróty klawiszowe.
                fixed (char* label = item.Hint.Length > 0 ? $"{item.Label}\t{item.Hint}" : item.Label)
                {
                    PInvoke.AppendMenu(menu, item.IsEnabled ? MENU_ITEM_FLAGS.MF_STRING : MENU_ITEM_FLAGS.MF_GRAYED, (nuint)item.Command, label);
                }

                if (item.IsDefault)
                {
                    PInvoke.SetMenuDefaultItem(menu, (uint)item.Command, 0);
                }
            }

            // Bez aktywacji okna menu nie zamknęłoby się po kliknięciu obok (KB135788).
            PInvoke.SetForegroundWindow(owner);
            var chosen = PInvoke.TrackPopupMenuEx(
                menu,
                (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_NONOTIFY | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN),
                x,
                y,
                owner,
                null);
            PInvoke.PostMessage(owner, PInvoke.WM_NULL, default, default);
            return chosen.Value == 0 ? null : (TrayCommand)chosen.Value;
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }
}
