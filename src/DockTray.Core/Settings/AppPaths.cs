namespace DockTray.Core.Settings;

/// <summary>
/// Dane aplikacji: <c>%LOCALAPPDATA%\DockTray.Data</c> (Windows), <c>~/Library/Application Support/DockTray.Data</c> (macOS),
/// <c>~/.local/share/DockTray.Data</c> (Linux). Zmienna DOCKTRAY_DATA_DIR podmienia folder, np. w testach.
/// </summary>
public static class AppPaths
{
    // Velopack instaluje aplikację w %LOCALAPPDATA%\DockTray i przy odinstalowaniu usuwa cały ten folder,
    // więc ustawienia muszą leżeć obok, a nie w środku.
    private const string FolderName = "DockTray.Data";

    public static string DataDirectory { get; } =
        Environment.GetEnvironmentVariable("DOCKTRAY_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                FolderName);

    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");
}
