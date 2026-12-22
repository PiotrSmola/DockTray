using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DockTray.FakeDocker;

namespace DockTray.UiTests;

/// <summary>
/// Pomiary do docs/raport-zasobow.md. Trwają kilkanaście minut, więc uruchamia je osobny workflow.
/// Każdy scenariusz zapisuje próbki do pliku CSV i podsumowanie do pliku Markdown.
/// </summary>
[Trait("Category", "Measurement")]
public sealed partial class MeasurementTests : IAsyncDisposable
{
    // Okno znika po 5 minutach od zamknięcia flyoutu.
    private static readonly TimeSpan s_untilWindowIsReleased = TimeSpan.FromMinutes(5.5);

    private readonly string _pipeName = "docktray_pomiary_" + Guid.NewGuid().ToString("N")[..8];
    private readonly FakeDockerServer _docker;
    private readonly List<string> _samples = ["scenariusz;faza;sekunda;pamiec_prywatna_mb;zbior_roboczy_mb;procesor_ms;uchwyty;gdi;user;watki;zadania_do_dockera"];
    private readonly List<string> _results = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string _scenario = "";

    public MeasurementTests() => _docker = FakeDockerServer.OnPipe(_pipeName);

    public async ValueTask DisposeAsync()
    {
        File.WriteAllLines(Path.Combine(Desktop.ArtifactsDirectory, $"probki-{_scenario}.csv"), _samples);
        File.WriteAllLines(Path.Combine(Desktop.ArtifactsDirectory, $"pomiary-{_scenario}.md"), ["| Pomiar | Wynik |", "| --- | --- |", .. _results]);
        await _docker.DisposeAsync();
    }

    [Fact]
    public async Task Przebieg()
    {
        _scenario = "przebieg";
        AddContainers(30);
        using var app = Start();
        await PhaseAsync(app, "rozruch", TimeSpan.FromSeconds(30));
        Record("Pamięć po starcie w tle, przed pierwszym otwarciem", app.Usage.PrivateMemory, "MB");
        await IdleAsync(app, "w tle przed otwarciem", TimeSpan.FromMinutes(2));

        Open(app);
        await PhaseAsync(app, "otwarty", TimeSpan.FromSeconds(10));
        Record("Pamięć z otwartym oknem, 30 kontenerów", app.Usage.PrivateMemory, "MB");
        await IdleAsync(app, "otwarty", TimeSpan.FromMinutes(1));
        app.Screenshot("30-pomiar");

        Close(app);
        await PhaseAsync(app, "zamknięty", TimeSpan.FromSeconds(10));
        Record("Pamięć 10 s po zamknięciu", app.Usage.PrivateMemory, "MB");
        await PhaseAsync(app, "zamknięty", s_untilWindowIsReleased - TimeSpan.FromSeconds(10));
        Record("Pamięć 5,5 min po zamknięciu", app.Usage.PrivateMemory, "MB");
        Record("Zbiór roboczy 5,5 min po zamknięciu", app.Usage.WorkingSet, "MB");
        await IdleAsync(app, "w tle po zwolnieniu okna", TimeSpan.FromMinutes(2));

        Open(app);
        Close(app);
        var times = OpenTimes(app);
        Record("Otwarcie: pierwsze", times[0].Milliseconds, "ms");
        Record("Otwarcie: okno utworzone od nowa po 5 min", times[^1].Milliseconds, "ms");
        SaveLog(app);
        Assert.True(times[^1].IsCold, "Po 5 minutach okno powinno zostać zwolnione.");
    }

    [Fact]
    public async Task Obciazenie()
    {
        _scenario = "obciazenie";
        AddContainers(100);
        using var app = Start();
        await PhaseAsync(app, "rozruch", TimeSpan.FromSeconds(20));
        Record("Pamięć w tle, 100 kontenerów", app.Usage.PrivateMemory, "MB");
        await BurstAsync(app, "zdarzenia przy zamkniętym oknie");
        Open(app);
        await PhaseAsync(app, "otwarty", TimeSpan.FromSeconds(10));
        Record("Pamięć z otwartym oknem, 100 kontenerów", app.Usage.PrivateMemory, "MB");
        await BurstAsync(app, "zdarzenia przy otwartym oknie");
        Record("Pamięć po obu seriach zdarzeń", app.Usage.PrivateMemory, "MB");
        Close(app);
    }

    [Fact]
    public async Task Wycieki()
    {
        _scenario = "wycieki";
        AddContainers(30);
        using var app = Start();
        await PhaseAsync(app, "rozruch", TimeSpan.FromSeconds(15));
        for (var i = 1; i <= 200; i++)
        {
            Open(app);
            Close(app);
            if (i is 10 or 50 or 100 or 150 or 200)
            {
                await PhaseAsync(app, $"po {i} otwarciach", TimeSpan.FromSeconds(5));
                var usage = app.Usage;
                _results.Add(string.Create(CultureInfo.InvariantCulture, $"| Po {i} otwarciach | {usage.PrivateMemory:0.#} MB, {usage.Handles} uchwytów, {usage.GdiObjects} GDI, {usage.UserObjects} USER, {usage.Threads} wątków |"));
            }
        }

        var warm = OpenTimes(app).Where(t => !t.IsCold).Select(t => t.Milliseconds).Order().ToList();
        Record("Otwarcie gotowego okna: mediana", warm[warm.Count / 2], "ms");
        Record("Otwarcie gotowego okna: 95. percentyl", warm[warm.Count * 95 / 100], "ms");
        Record("Otwarcie gotowego okna: najdłuższe", warm[^1], "ms");
        await PhaseAsync(app, "po zwolnieniu okna", s_untilWindowIsReleased);
        Record("Pamięć 5,5 min po ostatnim zamknięciu", app.Usage.PrivateMemory, "MB");
        SaveLog(app);
    }

    private static void Open(DockTrayApp app)
    {
        Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);
        app.WaitForFlyout();
    }

    private static void Close(DockTrayApp app)
    {
        Desktop.Press(Keys.Escape);
        app.WaitUntilClosed();
        Thread.Sleep(350);
    }

    private static List<(int Milliseconds, bool IsCold)> OpenTimes(DockTrayApp app) =>
        [.. OpenTime().Matches(app.ReadLog()).Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value == "nowe okno"))];

    private DockTrayApp Start()
    {
        var watch = Stopwatch.StartNew();
        var app = new DockTrayApp("npipe:////./pipe/" + _pipeName, """{ "language": "pl", "autostart": false }""", "--background");
        while (_docker.EventSubscribers == 0)
        {
            Thread.Sleep(5);
        }

        Record("Od uruchomienia do połączenia z Dockerem", watch.ElapsedMilliseconds, "ms");
        return app;
    }

    private void AddContainers(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _docker.Add(FakeContainer.Compose($"projekt-{i / 5}", $"usluga-{i}", "postgres:16", running: i % 2 == 0, null, new() { [5400 + i] = 5432 }));
        }
    }

    /// <summary>10 zdarzeń na sekundę przez minutę: na zmianę start i zatrzymanie.</summary>
    private async Task BurstAsync(DockTrayApp app, string name)
    {
        var container = _docker.Add(FakeContainer.Compose("projekt-0", "zmienny", "postgres:16", running: false), announce: true);
        var before = (app.Usage.Processor, _docker.Requests.Count);
        var phase = PhaseAsync(app, name, TimeSpan.FromSeconds(60));
        for (var i = 0; !phase.IsCompleted; i++)
        {
            if (i % 2 == 0)
            {
                _docker.Start(container);
            }
            else
            {
                _docker.Stop(container);
            }

            await Task.Delay(100);
        }

        RecordProcessor(app, name + " (10 na sekundę)", before, 60);
    }

    private async Task IdleAsync(DockTrayApp app, string name, TimeSpan duration)
    {
        var before = (app.Usage.Processor, _docker.Requests.Count);
        await PhaseAsync(app, name, duration);
        RecordProcessor(app, "bezczynność, " + name, before, duration.TotalSeconds);
    }

    private void RecordProcessor(DockTrayApp app, string name, (double Processor, int Requests) before, double seconds)
    {
        var used = app.Usage.Processor - before.Processor;
        _results.Add(string.Create(CultureInfo.InvariantCulture, $"| Procesor: {name} | {used:0} ms w {seconds:0} s ({used / seconds / 10:0.###}% jednego rdzenia) |"));
        _results.Add($"| Zapytania do Dockera: {name} | {_docker.Requests.Count - before.Requests} |");
    }

    private async Task PhaseAsync(DockTrayApp app, string phase, TimeSpan duration)
    {
        for (var watch = Stopwatch.StartNew(); watch.Elapsed < duration;)
        {
            var u = app.Usage;
            _samples.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_scenario};{phase};{_clock.Elapsed.TotalSeconds:0.0};{u.PrivateMemory:0.00};{u.WorkingSet:0.00};{u.Processor:0};{u.Handles};{u.GdiObjects};{u.UserObjects};{u.Threads};{_docker.Requests.Count}"));
            var left = duration - watch.Elapsed;
            await Task.Delay(left < TimeSpan.FromSeconds(2) ? (left > TimeSpan.Zero ? left : TimeSpan.Zero) : TimeSpan.FromSeconds(2));
        }
    }

    private void SaveLog(DockTrayApp app) => File.WriteAllText(Path.Combine(Desktop.ArtifactsDirectory, $"log-{_scenario}.txt"), app.ReadLog());

    private void Record(string name, double value, string unit) => _results.Add(string.Create(CultureInfo.InvariantCulture, $"| {name} | {value:0.#} {unit} |"));

    [GeneratedRegex(@"Flyout otwarty w (\d+) ms \(([^)]+)\)")]
    private static partial Regex OpenTime();
}
