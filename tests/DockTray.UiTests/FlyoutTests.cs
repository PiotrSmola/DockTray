using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Forms;
using DockTray.FakeDocker;
using Microsoft.Win32;

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace DockTray.UiTests;

/// <summary>Scenariusze z docs/manual-test.md wykonywane prawdziwą myszą i klawiaturą.</summary>
public sealed class FlyoutTests : IAsyncLifetime
{
    private const string PipeName = "docktray_ui";
    private const string DockerHost = "npipe:////./pipe/" + PipeName;
    private const string Settings = """{ "language": "pl", "autostart": false, "pinned": ["minio"], "collapsedProjects": ["ml-lab"] }""";
    private const string ThemeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private FakeDockerServer _docker = null!;

    public ValueTask InitializeAsync()
    {
        _docker = FakeDockerServer.OnPipe(PipeName);
        SampleData.Fill(_docker);
        SetTheme(light: false);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => _docker.DisposeAsync();

    [Fact]
    public void Lista_przelaczniki_i_bledy()
    {
        using var app = new DockTrayApp(DockerHost, Settings);
        var flyout = app.WaitForFlyout();
        app.FindNamed("Kontener web, działa", ControlType.Button);
        Assert.Equal("Działa · 5 z 9 kontenerów", app.Find("EngineStatus").Current.Name);
        app.Screenshot("01-lista-ciemna");

        // Najechanie pokazuje przyciski zamiast portu.
        Desktop.MoveTo(app.FindNamed("Kontener web, działa", ControlType.ListItem));
        var row = app.FindNamed("Kontener web, działa", ControlType.ListItem).Current.BoundingRectangle;
        Assert.True(row.Contains(app.FindNamed("Pokaż logi", ControlType.Button).Current.BoundingRectangle), "Przyciski są w innym wierszu.");
        app.Screenshot("02-najechanie");

        Desktop.Click(app.FindNamed("Kontener mail, zatrzymany", ControlType.Button));
        app.FindNamed("Kontener mail, działa", ControlType.Button);
        app.FindNamed("Projekt blog, działa 2 z 2", ControlType.Button);

        // Zatrzymanie całego projektu: w trakcie widać kręciołek, potem przełącznik wyłączony.
        Desktop.Click(app.FindNamed("Projekt sklep, działa 3 z 3", ControlType.Button));
        app.Screenshot("03-zatrzymywanie");
        app.FindNamed("Projekt sklep, działa 0 z 3", ControlType.Button);

        Desktop.Press(Keys.End);
        Desktop.Click(app.FindNamed("Kontener postgres-test, zakończony (kod 1)", ControlType.Button));
        app.WaitFor(() => app.Flyout?.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Nie udało się uruchomić „postgres-test”")), "pasek błędu");
        app.Screenshot("04-blad");
        Assert.Contains("Port 5432 jest już zajęty przez inny proces.", app.Dump());
        Assert.DoesNotContain("Nieobsłużony", app.ReadLog());
    }

    [Fact]
    public void Klawiatura_menu_wiersza_i_wyszukiwanie()
    {
        using var app = new DockTrayApp(DockerHost, Settings);
        app.WaitForFlyout();
        app.FindNamed("Kontener web, działa", ControlType.Button);

        // Pierwszy wiersz to przypięte minio.
        Desktop.Press(Keys.Home);
        Desktop.Press(Keys.Space);
        app.FindNamed("Kontener minio, zatrzymany", ControlType.Button);

        // Strzałka w dół omija tytuł sekcji i trafia na projekt blog; Enter go zwija.
        Desktop.Press(Keys.Down);
        Desktop.Press(Keys.Enter);
        app.WaitFor(() => app.Settings.Contains("\"blog\"") ? "zwinięty" : null, "zapis zwinięcia projektu");
        app.Screenshot("05-klawiatura");
        Desktop.Press(Keys.Enter);

        Desktop.Click(app.FindNamed("Kontener web, działa", ControlType.ListItem), right: true);
        app.WaitFor(() => FindAnywhere("Kopiuj ID"), "menu wiersza");
        app.Screenshot("06-menu-wiersza");
        Desktop.Click(FindAnywhere("Przypnij")!);
        app.WaitFor(() => app.Settings.Contains("blog/web") ? "przypięty" : null, "zapis przypięcia");

        Desktop.Press(Keys.ControlKey, Keys.F);
        Desktop.Press(Keys.R);
        Desktop.Press(Keys.E);
        Desktop.Press(Keys.D);
        app.WaitFor(() => app.Flyout!.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Kontener web, działa")) is null ? "przefiltrowane" : null, "filtrowanie");
        app.FindNamed("Kontener cache, działa", ControlType.Button);
        app.Screenshot("07-wyszukiwanie");

        // Pierwszy Esc czyści pole, drugi zamyka.
        Desktop.Press(Keys.Escape);
        app.FindNamed("Kontener db, działa", ControlType.Button);
        Desktop.Press(Keys.Escape);
        app.WaitUntilClosed();
        Assert.DoesNotContain("Nieobsłużony", app.ReadLog());
    }

    [Fact]
    public void Okno_otwarte_skrotem_od_razu_przyjmuje_klawiature()
    {
        using var app = new DockTrayApp(DockerHost, Settings, "--background");
        app.WaitFor(() => Desktop.FindWindow("DockTray.MessageWindow", null) != 0 ? "jest" : null, "okno komunikatów");
        Thread.Sleep(1500);

        // Najpierw okno tworzone od nowa, potem już gotowe.
        for (var i = 0; i < 2; i++)
        {
            Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);
            app.WaitForFlyout();
            Desktop.Press(Keys.Escape);
            app.WaitUntilClosed();
            Thread.Sleep(400);
        }
    }

    [Fact]
    public void Otwieranie_zamykanie_skrot_i_druga_instancja()
    {
        using var app = new DockTrayApp(DockerHost, Settings, "--background");
        app.WaitFor(() => Desktop.FindWindow("DockTray.MessageWindow", null) != 0 ? "jest" : null, "okno komunikatów");
        Thread.Sleep(1500);
        Assert.Null(app.Flyout);

        var icon = app.WaitFor(FindTrayIcon, "ikona DockTray");
        Thread.Sleep(500);
        Desktop.Screenshot("00-ikona");
        Desktop.Click(icon);
        app.WaitForFlyout();
        Desktop.ClickAt(200, 300);
        app.WaitUntilClosed();
        Thread.Sleep(400);

        Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);
        app.WaitForFlyout();
        Desktop.Press(Keys.LWin, Keys.ShiftKey, Keys.D);
        app.WaitUntilClosed();

        using (var second = app.Launch(DockerHost))
        {
            Assert.True(second.WaitForExit(5000), "Druga instancja powinna się zakończyć.");
            Assert.Equal(0, second.ExitCode);
        }

        app.WaitForFlyout();
        Desktop.Press(Keys.Escape);
        app.WaitUntilClosed();
        Thread.Sleep(400);
        DockTrayApp.ClickTrayIcon();
        app.WaitForFlyout();

        // Alt+F4 tylko chowa okno, więc następne otwarcie musi działać.
        Desktop.Press(Keys.Menu, Keys.F4);
        app.WaitUntilClosed();
        Thread.Sleep(400);
        DockTrayApp.ClickTrayIcon();
        app.WaitForFlyout();
        DockTrayApp.ClickTrayIcon();
        app.WaitUntilClosed();

        DockTrayApp.OpenTrayMenu(700, 500);
        app.WaitFor(() => FindAnywhere("Zakończ DockTray"), "menu ikony");
        Thread.Sleep(300);
        Desktop.Screenshot("08-menu-ikony");
        Desktop.Click(FindAnywhere("Zakończ DockTray")!);
        Assert.True(app.WaitForExit(), "„Zakończ” powinno zamknąć aplikację.");
    }

    [Fact]
    public void Ustawienia_jezyk_motyw_i_powiadomienie()
    {
        using var app = new DockTrayApp(DockerHost, Settings);
        app.WaitForFlyout();
        app.FindNamed("Kontener web, działa", ControlType.Button);

        Desktop.Click(app.Find("SettingsButton"));
        app.Find("BackButton");
        app.Screenshot("09-ustawienia");
        var showStopped = app.Find("ShowStopped");
        DockTrayApp.ScrollIntoView(showStopped);
        Desktop.Click(app.Find("ShowStopped"));
        app.WaitFor(() => app.Settings.Contains("\"showStopped\": false") ? "zapisane" : null, "zapis ustawienia");

        var hotkey = app.Find("ChangeHotkeyButton");
        DockTrayApp.ScrollIntoView(hotkey);
        Thread.Sleep(200);
        app.Screenshot("10-ustawienia-dol");
        Desktop.Click(app.Find("ChangeHotkeyButton"));
        Desktop.Press(Keys.ControlKey, Keys.Menu, Keys.J);
        app.WaitFor(() => app.Settings.Contains("Ctrl\\u002BAlt\\u002BJ") || app.Settings.Contains("Ctrl+Alt+J") ? "zapisany" : null, "nowy skrót");

        Desktop.Click(app.Find("BackButton"));
        app.FindNamed("Kontener web, działa", ControlType.Button);
        Assert.DoesNotContain("postgres-test", app.Dump());

        SetTheme(light: true);
        Thread.Sleep(800);
        app.Screenshot("11-lista-jasna");
        Desktop.Click(app.Find("SettingsButton"));
        app.Find("BackButton");
        app.Screenshot("12-ustawienia-jasne");
        Desktop.Press(Keys.Escape);
        Desktop.Press(Keys.Escape);
        app.WaitUntilClosed();

        TurnOffDoNotDisturb(app);
        ShowControlNotification();
        _docker.Die(_docker.Find("minio"), 1);
        app.WaitFor(() => FindToast("Kontener minio padł"), "powiadomienie o awarii");
        Desktop.Screenshot("13-powiadomienie");
        Assert.DoesNotContain("Nieobsłużony", app.ReadLog());
    }

    [Fact]
    public void Ikona_wraca_po_restarcie_Explorera()
    {
        using var app = new DockTrayApp(DockerHost, Settings, "--background");
        app.WaitFor(FindTrayIcon, "ikona DockTray");

        foreach (var explorer in Process.GetProcessesByName("explorer"))
        {
            explorer.Kill();
            explorer.WaitForExit();
        }

        Thread.Sleep(3000);
        if (Process.GetProcessesByName("explorer").Length == 0)
        {
            Process.Start("explorer.exe");
        }

        Thread.Sleep(5000);
        Desktop.Click(app.WaitFor(FindTrayIcon, "ikona DockTray po restarcie Explorera"));
        app.WaitForFlyout();
        Desktop.Screenshot("18-po-restarcie-explorera");
    }

    [Fact]
    public async Task Silnik_wylaczony_kolejka_i_zatrzymanie()
    {
        // docker.exe i Docker Desktop.exe to kopie fałszywego Dockera; tak samo wygląda instalacja bez administratora.
        var desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DockerDesktop");
        var bin = Path.Combine(desktop, "resources", "bin");
        InstallFakeDockerDesktop(desktop, bin);

        // Zapamiętane kontenery z poprzedniego uruchomienia.
        const string known = """
            { "language": "pl", "autostart": false, "lastKnown": [
              { "key": "minio", "name": "minio", "image": "minio/minio" },
              { "key": "sklep/api", "name": "sklep-api-1", "image": "sklep-api:dev", "project": "sklep", "workingDir": "D:\\projekty\\sklep" },
              { "key": "sklep/db", "name": "sklep-db-1", "image": "postgres:16", "project": "sklep", "workingDir": "D:\\projekty\\sklep" }] }
            """;
        using var app = new DockTrayApp(null, known);
        app.WaitForFlyout();
        app.WaitFor(() => app.Find("MessageTitle").Current.Name == "Docker nie działa" ? "tak" : null, "ekran wyłączonego silnika");
        app.Screenshot("14-silnik-wylaczony");

        Desktop.Click(app.Find("LastKnownButton"));
        Desktop.Click(app.FindNamed("Projekt sklep, działa 0 z 2", ControlType.Button));
        app.WaitFor(() => app.Find("EngineStatus").Current.Name == "Uruchamianie…" ? "tak" : null, "start silnika");
        await Task.Delay(1500);
        app.Screenshot("15-silnik-startuje");

        app.FindNamed("Projekt sklep, działa 3 z 3", ControlType.Button);
        Desktop.Click(app.Find("MoreButton"));
        app.WaitFor(() => FindAnywhere("Zatrzymaj Docker"), "menu silnika");
        app.Screenshot("16-menu-silnika");
        Desktop.Click(FindAnywhere("Zatrzymaj Docker")!);
        app.Find("ConfirmationText");
        app.Screenshot("17-potwierdzenie");
        Desktop.Click(app.Find("ConfirmButton"));
        app.WaitFor(() => app.Find("EngineStatus").Current.Name == "Nie działa" ? "tak" : null, "zatrzymanie silnika");
        Assert.DoesNotContain("Nieobsłużony", app.ReadLog());
    }

    private static void InstallFakeDockerDesktop(string desktop, string bin)
    {
        Directory.CreateDirectory(bin);
        var source = Path.GetDirectoryName(typeof(FakeDockerServer).Assembly.Location)!;
        foreach (var file in Directory.GetFiles(source, "DockTray.FakeDocker.*"))
        {
            File.Copy(file, Path.Combine(bin, Path.GetFileName(file)), overwrite: true);
        }

        File.Copy(Path.Combine(source, "DockTray.FakeDocker.exe"), Path.Combine(bin, "docker.exe"), overwrite: true);
        File.WriteAllBytes(Path.Combine(desktop, "Docker Desktop.exe"), []);
    }

    /// <summary>Windows Server ma ten tryb włączony od początku i chowa powiadomienia.</summary>
    private static void TurnOffDoNotDisturb(DockTrayApp app)
    {
        Desktop.Press(Keys.LWin, Keys.N);
        var center = app.WaitFor(FindNotificationCenter, "centrum powiadomień");

        // Treść centrum dorysowuje się chwilę po jego otwarciu.
        Thread.Sleep(1500);
        if (IsQuiet())
        {
            Desktop.Click(center.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DoNotDisturbButton")));
            app.WaitFor(() => IsQuiet() ? null : "wyłączony", "wyłączenie trybu „Nie przeszkadzać”");
        }

        bool IsQuiet() => center.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Do not disturb is on")) is not null;

        Desktop.Screenshot("13-centrum-powiadomien");
        Desktop.Press(Keys.Escape);
        Thread.Sleep(500);
    }

    /// <summary>
    /// Pierwsze powiadomienie po wyłączeniu tego trybu Windows czasem gubi, niezależnie od programu.
    /// Zwykły dymek sprawdza, że pulpit już je pokazuje.
    /// </summary>
    private static void ShowControlNotification()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var icon = new NotifyIcon { Icon = System.Drawing.SystemIcons.Information, Visible = true };
            icon.ShowBalloonTip(5000, "Kontrola", "Zwykły dymek systemowy", ToolTipIcon.Info);
            for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 3000; Thread.Sleep(50))
            {
                Application.DoEvents();
                if (FindToast("Kontrola") is not null)
                {
                    // Następne powiadomienie czeka, aż to zniknie.
                    Thread.Sleep(6000);
                    return;
                }
            }
        }

        Desktop.Screenshot("blad-kontrola");
        using var extra = new NotifyIcon { Icon = System.Drawing.SystemIcons.Information, Visible = true };
        extra.ShowBalloonTip(5000, "Kontrola", "Zwykły dymek systemowy", ToolTipIcon.Info);
        var lines = new List<string>();
        for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 3000; Thread.Sleep(50)) Application.DoEvents();
        var area = Screen.PrimaryScreen!.WorkingArea;
        foreach (var (dx, dy) in new[] { (230, 74), (255, 74), (300, 74), (200, 100) })
        {
            var e = AutomationElement.FromPoint(new System.Windows.Point(area.Right - dx, area.Bottom - dy));
            lines.Add($"-- {dx},{dy}");
            for (; e is not null; e = TreeWalker.RawViewWalker.GetParent(e)) lines.Add($"{e.Current.ControlType.ProgrammaticName} {e.Current.ClassName} [{e.Current.AutomationId}] {e.Current.Name} pid {e.Current.ProcessId} {e.Current.BoundingRectangle}");
        }
        Desktop.Screenshot("blad-kontrola2");
        File.WriteAllLines(Path.Combine(Desktop.ArtifactsDirectory, "lancuch.txt"), lines);
        Assert.Fail("Windows nie pokazuje żadnych powiadomień.");
    }

    /// <summary>Centrum powiadomień nie jest dzieckiem pulpitu w drzewie UI Automation, ale dostaje fokus.</summary>
    private static AutomationElement? FindNotificationCenter()
    {
        for (var element = AutomationElement.FocusedElement; element is not null; element = TreeWalker.ControlViewWalker.GetParent(element))
        {
            if (element.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.AutomationIdProperty, "NotificationCenterGrid")) is not null)
            {
                return element;
            }
        }

        return null;
    }

    /// <summary>Okna powiadomień nie ma w żadnym spisie okien, więc pytamy o to, co leży w prawym dolnym rogu ekranu.</summary>
    private static AutomationElement? FindToast(string title)
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        var element = AutomationElement.FromPoint(new System.Windows.Point(area.Right - 230, area.Bottom - 74));
        for (; element is not null && element != AutomationElement.RootElement; element = TreeWalker.RawViewWalker.GetParent(element))
        {
            if (element.FindFirst(TreeScope.Subtree, new PropertyCondition(AutomationElement.NameProperty, title)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // Menu są osobnymi oknami, poza drzewem flyoutu.
    private static AutomationElement? FindAnywhere(string name) => AutomationElement.RootElement
        .FindAll(TreeScope.Children, Condition.TrueCondition)
        .Cast<AutomationElement>()
        .Where(w => w.Current.ClassName is "#32768" or "Microsoft.UI.Content.PopupWindowSiteBridge" || w.Current.Name is "DockTray" or "PopupHost")
        .Select(w => w.FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                new OrCondition(new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.NameProperty, name + "\twsl --shutdown")))))
        .FirstOrDefault(e => e is not null);

    /// <summary>Windows chowa nowe ikony pod strzałką, więc w razie potrzeby trzeba ją rozwinąć.</summary>
    private static AutomationElement? FindTrayIcon()
    {
        if ((FindInTaskbar("Shell_TrayWnd", "Docker:") ?? FindInTaskbar("TopLevelWindowForOverflowXamlIsland", "Docker")) is { Current.IsOffscreen: false } icon)
        {
            return icon;
        }

        if (FindInTaskbar("Shell_TrayWnd", "Hidden Icons") is { } arrow)
        {
            Desktop.Click(arrow);
            Thread.Sleep(700);
        }

        return null;
    }

    private static AutomationElement? FindInTaskbar(string windowClass, string namePart) => AutomationElement.RootElement
        .FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, windowClass))?
        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
        .Cast<AutomationElement>()
        .FirstOrDefault(e => e.Current.Name.Contains(namePart, StringComparison.Ordinal));

    private static void SetTheme(bool light)
    {
        var value = light ? 1 : 0;
        Registry.SetValue(ThemeKey, "SystemUsesLightTheme", value);
        Registry.SetValue(ThemeKey, "AppsUseLightTheme", value);
        Desktop.SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 2, 1000, out _);
    }
}
