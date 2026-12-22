using System.Runtime.InteropServices;

namespace DockTray.App.Interop;

/// <summary>
/// Ciemne menu natywne. Windows nie ma na to publicznego API; te same dwie funkcje uxtheme.dll wywołuje Eksplorator.
/// Gdyby kiedyś zniknęły, menu po prostu zostanie jasne.
/// </summary>
internal static partial class NativeMenuTheme
{
    private const int AllowDark = 1;

    public static void FollowSystem()
    {
        try
        {
            SetPreferredAppMode(AllowDark);
            FlushMenuThemes();
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    [LibraryImport("uxtheme.dll", EntryPoint = "#135")]
    private static partial int SetPreferredAppMode(int mode);

    [LibraryImport("uxtheme.dll", EntryPoint = "#136")]
    private static partial void FlushMenuThemes();
}
