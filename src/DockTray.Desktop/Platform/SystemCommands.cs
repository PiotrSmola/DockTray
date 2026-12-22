using DockTray.Core.Engine;

namespace DockTray.Desktop.Platform;

/// <summary>Powiadomienia, terminal i otwieranie adresów przez programy, które system już ma.</summary>
internal sealed class SystemCommands(IProcessRunner processes)
{
    private static readonly (string Program, string[] Prefix)[] s_terminals =
    [
        ("x-terminal-emulator", ["-e"]),
        ("gnome-terminal", ["--"]),
        ("ptyxis", ["--"]),
        ("kgx", ["--"]),
        ("konsole", ["-e"]),
        ("xfce4-terminal", ["-x"]),
        ("kitty", []),
        ("alacritty", ["-e"]),
        ("xterm", ["-e"]),
    ];

    public void Open(string target) => processes.Launch(OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open", [target]);

    public void Notify(string title, string text)
    {
        if (OperatingSystem.IsMacOS())
        {
            // Teksty idą jako argumenty, a nie wewnątrz skryptu, więc cudzysłowy niczego nie zepsują.
            processes.Launch("/usr/bin/osascript",
            [
                "-e", "on run argv",
                "-e", "display notification (item 2 of argv) with title (item 1 of argv)",
                "-e", "end run",
                title, text,
            ]);
        }
        else
        {
            processes.Launch("notify-send", ["--app-name=DockTray", "--icon=dialog-warning", title, text]);
        }
    }

    public void ShowLogs(string containerName)
    {
        // Docker pozwala w nazwach tylko na [a-zA-Z0-9_.-], więc nazwa jest bezpieczna w poleceniu powłoki.
        string[] docker = ["docker", "logs", "--follow", "--tail", "500", containerName];
        if (OperatingSystem.IsMacOS())
        {
            processes.Launch("/usr/bin/osascript",
            [
                "-e", $"tell application \"Terminal\" to do script \"{string.Join(' ', docker)}\"",
                "-e", "tell application \"Terminal\" to activate",
            ]);
            return;
        }

        // Dla zatrzymanego kontenera docker logs od razu się kończy; powłoka na końcu trzyma okno otwarte.
        string[] command = ["sh", "-c", $"{string.Join(' ', docker)}; exec \"${{SHELL:-sh}}\""];
        foreach (var (program, prefix) in s_terminals)
        {
            if (processes.Launch(program, [.. prefix, .. command]))
            {
                return;
            }
        }
    }
}
