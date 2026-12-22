using System.Diagnostics;
using System.Windows.Automation;

namespace DockTray.UiTests;

/// <summary>Zużycie zasobów w danej chwili: pamięć w MB, procesor w ms od startu procesu.</summary>
internal sealed record ResourceUsage(double PrivateMemory, double WorkingSet, double Processor, int Handles, int GdiObjects, int UserObjects, int Threads);

/// <summary>Uruchomiona aplikacja z własnym folderem danych.</summary>
internal sealed class DockTrayApp : IDisposable
{
    private const uint TrayMessage = 0x8001;
    private const int IconSelected = 0x0400;
    private const int ContextMenu = 0x007B;

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(15);

    private Process _process;

    public DockTrayApp(string? dockerHost, string settingsJson, params string[] arguments)
    {
        DataDirectory = Directory.CreateTempSubdirectory("docktray-ui").FullName;
        File.WriteAllText(Path.Combine(DataDirectory, "settings.json"), settingsJson);
        _process = Launch(dockerHost, arguments);
    }

    private DockTrayApp(Process process, string dataDirectory)
    {
        _process = process;
        DataDirectory = dataDirectory;
    }

    public static string Executable { get; } =
        Environment.GetEnvironmentVariable("DOCKTRAY_EXE") ?? throw new InvalidOperationException("Ustaw DOCKTRAY_EXE na ścieżkę opublikowanego DockTray.exe.");

    public string DataDirectory { get; }

    public ResourceUsage Usage
    {
        get
        {
            _process.Refresh();
            return new ResourceUsage(
                _process.PrivateMemorySize64 / 1024d / 1024d,
                _process.WorkingSet64 / 1024d / 1024d,
                _process.TotalProcessorTime.TotalMilliseconds,
                _process.HandleCount,
                Desktop.GetGuiResources(_process.Handle, 0),
                Desktop.GetGuiResources(_process.Handle, 1),
                _process.Threads.Count);
        }
    }

    public string Settings => File.ReadAllText(Path.Combine(DataDirectory, "settings.json"));

    public AutomationElement? Flyout => AutomationElement.RootElement.FindFirst(
        TreeScope.Children,
        new AndCondition(
            new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id),
            new PropertyCondition(AutomationElement.NameProperty, "DockTray"),
            new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));

    /// <summary>Przejmuje kopię uruchomioną przez instalator.</summary>
    public static DockTrayApp Attach(string dataDirectory) => new(FindProcess(exceptId: 0), dataDirectory);

    /// <summary>Czeka, aż aktualizacja zastąpi proces nowym.</summary>
    public void FollowRestart()
    {
        var old = _process;
        _process = FindProcess(old.Id);
        old.Dispose();
    }

    public Process Launch(string? dockerHost, params string[] arguments)
    {
        var info = new ProcessStartInfo(Executable, arguments) { UseShellExecute = false };
        info.Environment["DOCKTRAY_DATA_DIR"] = DataDirectory;
        info.Environment["DOCKTRAY_LOG"] = "debug";
        if (dockerHost is null)
        {
            info.Environment.Remove("DOCKER_HOST");
        }
        else
        {
            info.Environment["DOCKER_HOST"] = dockerHost;
        }

        return Process.Start(info)!;
    }

    public AutomationElement WaitForFlyout()
    {
        var flyout = WaitFor(() => Flyout, "flyout");

        // Drzewo UI Automation istnieje, zanim okno się narysuje i wjedzie na miejsce.
        Thread.Sleep(600);
        return flyout;
    }

    public void WaitUntilClosed() => WaitFor(() => Flyout is null ? "zamknięty" : null, "zamknięcie flyoutu");

    /// <summary>To samo, co kliknięcie ikony: komunikat, który w tej sytuacji wysyła Eksplorator.</summary>
    public static void ClickTrayIcon() => PostTray(IconSelected, 0, 0);

    public static void OpenTrayMenu(int x, int y) => PostTray(ContextMenu, x, y);

    public AutomationElement Find(string automationId) => WaitFor(
        () => Flyout?.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId)),
        automationId);

    public AutomationElement FindNamed(string name, ControlType type) => WaitFor(
        () => Flyout?.FindFirst(
            TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.ControlTypeProperty, type))),
        $"{type.ProgrammaticName} „{name}”");

    public static void ScrollIntoView(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out var pattern))
        {
            ((ScrollItemPattern)pattern).ScrollIntoView();
            Thread.Sleep(200);
        }
    }

    public void Screenshot(string name)
    {
        // Animacje przełączników i zmiany rozmiaru okna trwają ułamek sekundy.
        Thread.Sleep(400);
        Desktop.Screenshot(name, Flyout?.Current.BoundingRectangle);
    }

    /// <summary>Wszystkie nazwy elementów flyoutu – do komunikatu, gdy czegoś brakuje.</summary>
    public string Dump()
    {
        if (Flyout is not { } flyout)
        {
            return "(flyout zamknięty)";
        }

        var elements = flyout.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>();
        return string.Join('\n', elements.Select(e => $"{e.Current.ControlType.ProgrammaticName} [{e.Current.AutomationId}] {e.Current.Name}"));
    }

    public T WaitFor<T>(Func<T?> probe, string what)
        where T : class
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < s_patience)
        {
            if (_process.HasExited)
            {
                Assert.Fail("Aplikacja się zakończyła.\n" + ReadLog());
            }

            try
            {
                if (probe() is { } found)
                {
                    return found;
                }
            }
            catch (ElementNotAvailableException)
            {
                // Element zniknął w trakcie szukania – próbujemy dalej.
            }

            Thread.Sleep(50);
        }

        Desktop.Screenshot("blad-" + DateTime.Now.ToString("HHmmss"));
        Assert.Fail($"Nie doczekałem się: {what}\n{Dump()}\n{ReadLog()}");
        throw new UnreachableException();
    }

    public string ReadLog()
    {
        var directory = Path.Combine(DataDirectory, "logs");
        if (!Directory.Exists(directory))
        {
            return "(brak logu)";
        }

        return string.Join('\n', Directory.GetFiles(directory).Select(path =>
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd();
        }));
    }

    public bool WaitForExit() => _process.WaitForExit(s_patience);

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
            _process.WaitForExit();
        }

        File.WriteAllText(Path.Combine(Desktop.ArtifactsDirectory, $"log-{DateTime.Now:HHmmss}.txt"), ReadLog());
        _process.Dispose();
    }

    private static Process FindProcess(int exceptId)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(60))
        {
            // Po oknie, bo instalator uruchamia ten sam plik także na chwilę, ze swoimi argumentami.
            if (Desktop.FindWindow("DockTray.MessageWindow", null) is var window && window != 0
                && Desktop.GetWindowThreadProcessId(window, out var id) != 0 && id != exceptId)
            {
                var process = Process.GetProcessById(id);
                Assert.Contains(@"\current\", process.MainModule!.FileName);
                return process;
            }

            Thread.Sleep(100);
        }

        Desktop.Screenshot("blad-instalator");
        Assert.Fail("Zainstalowana aplikacja się nie uruchomiła.");
        throw new UnreachableException();
    }

    private static void PostTray(int notification, int x, int y)
    {
        var window = Desktop.FindWindow("DockTray.MessageWindow", null);
        Assert.NotEqual(0, window);
        Assert.True(Desktop.PostMessage(window, TrayMessage, (y << 16) | (x & 0xFFFF), notification | (1 << 16)));
    }
}
