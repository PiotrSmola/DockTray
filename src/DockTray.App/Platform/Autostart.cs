using Microsoft.Win32;

namespace DockTray.App.Platform;

/// <summary>Wpis w HKCU\...\Run. Nie wymaga uprawnień administratora i widać go w Menedżerze zadań.</summary>
internal static class Autostart
{
    public const string BackgroundArgument = "--background";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DockTray";

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            var command = $"\"{Environment.ProcessPath}\" {BackgroundArgument}";
            if (key.GetValue(ValueName) as string != command)
            {
                key.SetValue(ValueName, command);
            }
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
