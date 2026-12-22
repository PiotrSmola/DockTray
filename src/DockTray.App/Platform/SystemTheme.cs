using Microsoft.Win32;

namespace DockTray.App.Platform;

/// <summary>Motyw paska zadań. Flyout też go używa, tak jak systemowe flyouty głośności i sieci.</summary>
internal static class SystemTheme
{
    private const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsLight => Registry.GetValue(Key, "SystemUsesLightTheme", 0) is 1;
}
