using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;
using DockTray.FakeDocker;
using Microsoft.Win32;

namespace DockTray.UiTests;

[Trait("Category", "Diag")]
public sealed partial class DiagTests
{
    private static readonly List<string> s_log = [];

    [Fact]
    public async Task Skrot_i_escape()
    {
        await using var docker = FakeDockerServer.OnPipe("docktray_diag");
        docker.Add(new FakeContainer { Name = "k", State = "running" });
        using var app = new DockTrayApp("npipe:////./pipe/docktray_diag", """{ "language": "pl", "autostart": false }""", "--background");
        Thread.Sleep(3000);
        for (var i = 0; i < 4; i++)
        {
            Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);
            app.WaitForFlyout();
            State($"skrót {i} od razu");
            if (i is 1 or 3)
            {
                Thread.Sleep(1000);
                State($"skrót {i} po 1 s");
            }

            Desktop.Press(Keys.Escape);
            Thread.Sleep(1000);
            State($"skrót {i} po Esc");
            Desktop.Screenshot($"e{i}");
            Desktop.Press(Keys.Escape);
            Thread.Sleep(1000);
            State($"skrót {i} po drugim Esc");
        }
    }

    private static void State(string label)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        SHQueryUserNotificationState(out var state);
        var focus = "?";
        try
        {
            var f = AutomationElement.FocusedElement;
            focus = f.Current.ControlType.ProgrammaticName + " [" + f.Current.AutomationId + "] " + f.Current.Name;
        }
        catch (Exception ex)
        {
            focus = ex.GetType().Name;
        }

        s_log.Add($"{DateTime.Now:HH:mm:ss.fff} {label}: stan {state}, pierwszy plan {Process.GetProcessById(pid).ProcessName}, fokus {focus}");
        File.WriteAllLines(Path.Combine(Desktop.ArtifactsDirectory, "diag.txt"), s_log);
    }

    internal static void Series(FakeDockerServer docker, string name, string label)
    {
        State(label);
        docker.Die(docker.Find(name), 1);
        for (var i = 0; i < 3; i++)
        {
            Thread.Sleep(1300);
            Desktop.Screenshot($"d{label}-{i}");
        }

        Thread.Sleep(5000);
    }

    private static void SetTheme(bool light)
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        Registry.SetValue(key, "SystemUsesLightTheme", light ? 1 : 0);
        Registry.SetValue(key, "AppsUseLightTheme", light ? 1 : 0);
        Desktop.SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 2, 1000, out _);
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int processId);
}
