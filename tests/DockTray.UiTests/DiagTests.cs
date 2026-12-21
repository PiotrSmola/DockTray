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
    private readonly List<string> _log = [];
    private int _n;

    [Fact]
    public async Task Powiadomienia()
    {
        await using var docker = FakeDockerServer.OnPipe("docktray_diag");
        for (var i = 0; i < 12; i++)
        {
            docker.Add(new FakeContainer { Name = "k" + i, State = "running" });
        }

        Desktop.Press(Keys.LWin, Keys.N);
        Thread.Sleep(2500);
        var center = AutomationElement.FocusedElement;
        while (TreeWalker.ControlViewWalker.GetParent(center) is { } parent && parent != AutomationElement.RootElement)
        {
            center = parent;
        }

        Desktop.Click(center.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DoNotDisturbButton")));
        Thread.Sleep(1000);
        Desktop.Press(Keys.Escape);
        Thread.Sleep(1000);

        const string settings = """{ "language": "pl", "autostart": false }""";
        using (var app = new DockTrayApp("npipe:////./pipe/docktray_diag", settings))
        {
            app.WaitForFlyout();
            Desktop.Press(Keys.Escape);
            app.WaitUntilClosed();
            SetTheme(true);
            Thread.Sleep(1000);
            Die(docker, "okno+jasny");
            Die(docker, "okno+jasny-druga");
            SetTheme(false);
            Thread.Sleep(1000);
            Die(docker, "okno+ciemny");
        }

        using (var app = new DockTrayApp("npipe:////./pipe/docktray_diag", settings, "--background"))
        {
            Thread.Sleep(3000);
            Die(docker, "bez-okna");
            Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);
            app.WaitForFlyout();
            Desktop.Press(Keys.Escape);
            app.WaitUntilClosed();
            Die(docker, "po-oknie");
            Desktop.Press(Keys.LWin, Keys.N);
            Thread.Sleep(2000);
            Desktop.Press(Keys.Escape);
            Thread.Sleep(500);
            Die(docker, "po-oknie-i-centrum");
            SetTheme(true);
            Desktop.Press(Keys.LWin, Keys.N);
            Thread.Sleep(2000);
            Desktop.Press(Keys.Escape);
            Thread.Sleep(500);
            Die(docker, "motyw-i-centrum");
        }

        File.WriteAllLines(Path.Combine(Desktop.ArtifactsDirectory, "diag.txt"), _log);
    }

    private void Die(FakeDockerServer docker, string label)
    {
        var n = _n++;
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        SHQueryUserNotificationState(out var state);
        _log.Add($"{n} {label}: stan {state}, pierwszy plan {Process.GetProcessById(pid).ProcessName}");
        docker.Die(docker.Find("k" + n), 1);
        for (var i = 0; i < 3; i++)
        {
            Thread.Sleep(1300);
            Desktop.Screenshot($"d{n}-{label}-{i}");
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
