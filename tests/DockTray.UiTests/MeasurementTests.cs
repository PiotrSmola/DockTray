using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DockTray.FakeDocker;

namespace DockTray.UiTests;

/// <summary>Pomiary z sekcji „Wydajność” planu. Trwają kilka minut, więc uruchamia je osobny workflow.</summary>
[Trait("Category", "Measurement")]
public sealed partial class MeasurementTests
{
    private const string PipeName = "docktray_pomiary";

    // Okno znika po 5 minutach od zamknięcia flyoutu.
    private static readonly TimeSpan s_untilWindowIsReleased = TimeSpan.FromMinutes(5.5);

    [Fact]
    public async Task Pamiec_procesor_i_czas_otwarcia()
    {
        await using var docker = FakeDockerServer.OnPipe(PipeName);
        for (var i = 0; i < 30; i++)
        {
            docker.Add(FakeContainer.Compose($"projekt-{i / 5}", $"usluga-{i}", "postgres:16", running: i % 2 == 0, null, new() { [5400 + i] = 5432 }));
        }

        var results = new List<string>();
        using var app = new DockTrayApp("npipe:////./pipe/" + PipeName, """{ "language": "pl", "autostart": false }""", "--background");
        await Task.Delay(5000);
        Record("Pamięć po starcie w tle", app.PrivateMegabytes, "MB");

        OpenAndClose();
        for (var i = 0; i < 10; i++)
        {
            OpenAndClose();
        }

        Toggle();
        app.WaitForFlyout();
        await Task.Delay(1000);
        Record("Pamięć z otwartym flyoutem, 30 kontenerów", app.PrivateMegabytes, "MB");
        app.Screenshot("30-pomiar");
        Desktop.Press(Keys.Escape);
        app.WaitUntilClosed();
        await Task.Delay(2000);
        Record("Pamięć tuż po zamknięciu", app.PrivateMegabytes, "MB");

        await Task.Delay(s_untilWindowIsReleased);
        Record("Pamięć 5 minut po zamknięciu", app.PrivateMegabytes, "MB");

        var before = app.ProcessorTime;
        await Task.Delay(TimeSpan.FromSeconds(60));
        Record("Czas procesora w spoczynku przez 60 s", (app.ProcessorTime - before).TotalMilliseconds, "ms");

        OpenAndClose();
        var times = OpenTime().Matches(app.ReadLog()).Select(m => (Milliseconds: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), IsCold: m.Groups[2].Value == "nowe okno")).ToList();
        Record("Otwarcie: pierwsze", times[0].Milliseconds, "ms");
        Record("Otwarcie: okno utworzone od nowa", times[^1].Milliseconds, "ms");
        Record("Otwarcie: gotowe okno, mediana", times.Where(t => !t.IsCold).Select(t => t.Milliseconds).Order().ElementAt(times.Count(t => !t.IsCold) / 2), "ms");

        File.WriteAllLines(Path.Combine(Desktop.ArtifactsDirectory, "pomiary.md"), ["| Pomiar | Wynik |", "| --- | --- |", .. results]);
        Assert.True(times[^1].IsCold, "Po 5 minutach okno powinno zostać zwolnione.");

        void OpenAndClose()
        {
            Toggle();
            app.WaitForFlyout();
            Desktop.Press(Keys.Escape);
            app.WaitUntilClosed();
            Thread.Sleep(400);
        }

        void Record(string name, double value, string unit) => results.Add(string.Create(CultureInfo.InvariantCulture, $"| {name} | {value:0.#} {unit} |"));
    }

    private static void Toggle() => Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);

    [GeneratedRegex(@"Flyout otwarty w (\d+) ms \(([^)]+)\)")]
    private static partial Regex OpenTime();
}
