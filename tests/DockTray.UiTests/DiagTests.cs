using System.Windows.Automation;
using System.Windows.Forms;
using DockTray.FakeDocker;

namespace DockTray.UiTests;

[Trait("Category", "Diag")]
public sealed class DiagTests
{
    [Fact]
    public async Task Powiadomienia()
    {
        await using var docker = FakeDockerServer.OnPipe("docktray_diag");
        foreach (var n in new[] { "a", "b", "c", "d", "e" })
        {
            docker.Add(new FakeContainer { Name = n, State = "running" });
        }

        using var app = new DockTrayApp("npipe:////./pipe/docktray_diag", """{ "language": "pl", "autostart": false }""", "--background");
        Thread.Sleep(3000);

        Desktop.Press(Keys.LWin, Keys.N);
        Thread.Sleep(2000);
        var center = AutomationElement.FocusedElement;
        while (TreeWalker.ControlViewWalker.GetParent(center) is { } parent && parent != AutomationElement.RootElement)
        {
            center = parent;
        }

        Desktop.Click(center.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DoNotDisturbButton")));
        Thread.Sleep(1000);
        Desktop.Screenshot("d0-centrum");
        Desktop.Press(Keys.Escape);
        Thread.Sleep(500);

        Series(docker, "a", "1-zaraz-po-centrum");
        Series(docker, "b", "2-druga");
        Center("3-centrum");
        Thread.Sleep(5000);
        Series(docker, "c", "4-po-przerwie");

        using (var control = new NotifyIcon { Icon = System.Drawing.SystemIcons.Information, Visible = true })
        {
            control.ShowBalloonTip(5000, "Kontrola", "Zwykły dymek systemowy", ToolTipIcon.Warning);
            for (var i = 0; i < 4; i++)
            {
                var end = DateTime.UtcNow.AddSeconds(1);
                while (DateTime.UtcNow < end)
                {
                    Application.DoEvents();
                }

                Desktop.Screenshot($"d5-kontrola-{i}");
            }
        }

        Series(docker, "d", "6-po-kontroli");
        Center("7-centrum");
        File.WriteAllText(Path.Combine(Desktop.ArtifactsDirectory, "diag.txt"), app.ReadLog());
    }

    private static void Center(string name)
    {
        Desktop.Press(Keys.LWin, Keys.N);
        Thread.Sleep(1500);
        Desktop.Screenshot("d" + name);
        Desktop.Press(Keys.Escape);
        Thread.Sleep(500);
    }

    private static void Series(FakeDockerServer docker, string name, string label)
    {
        docker.Die(docker.Find(name), 1);
        for (var i = 0; i < 8; i++)
        {
            Thread.Sleep(900);
            Desktop.Screenshot($"d{label}-{i}");
        }
    }
}
