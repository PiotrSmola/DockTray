using System.Security;

namespace DockTray.Desktop.Platform;

/// <summary>Autostart bez uprawnień administratora: LaunchAgent (macOS) albo plik .desktop (Linux).</summary>
internal static class Autostart
{
    private const string MacLabel = "io.github.piotrsmola.docktray";

    // W AppImage ProcessPath wskazuje na tymczasowy punkt montowania, a plik użytkownika jest w zmiennej APPIMAGE.
    private static string Executable => Environment.GetEnvironmentVariable("APPIMAGE") ?? Environment.ProcessPath ?? "docktray";

    private static string FilePath
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return OperatingSystem.IsMacOS()
                ? Path.Combine(home, "Library", "LaunchAgents", MacLabel + ".plist")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "docktray.desktop");
        }
    }

    public static void Set(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }

            return;
        }

        var content = OperatingSystem.IsMacOS() ? CreatePlist() : CreateDesktopEntry();
        if (!File.Exists(FilePath) || File.ReadAllText(FilePath) != content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, content);
        }
    }

    private static string CreatePlist() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>Label</key><string>{MacLabel}</string>
          <key>ProgramArguments</key>
          <array><string>{SecurityElement.Escape(Executable)}</string><string>{Program.BackgroundArgument}</string></array>
          <key>RunAtLoad</key><true/>
        </dict>
        </plist>

        """;

    private static string CreateDesktopEntry()
    {
        var escaped = Executable.Replace("\\", "\\\\\\\\").Replace("\"", "\\\\\"").Replace("$", "\\\\$").Replace("`", "\\\\`").Replace("%", "%%");
        return $"""
            [Desktop Entry]
            Type=Application
            Name=DockTray
            Exec="{escaped}" {Program.BackgroundArgument}
            X-GNOME-Autostart-enabled=true

            """;
    }
}
