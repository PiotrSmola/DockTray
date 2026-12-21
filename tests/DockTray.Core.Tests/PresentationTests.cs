using DockTray.Core.Engine;
using DockTray.Core.Settings;
using DockTray.Core.State;
using DockTray.FakeDocker;
using DockTray.Presentation.Flyout;
using DockTray.Presentation.Localization;
using DockTray.Presentation.Platform;
using DockTray.Presentation.Updates;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockTray.Core.Tests;

public sealed class PresentationTests : IAsyncLifetime
{
    private readonly string _directory = Directory.CreateTempSubdirectory("docktray-vm").FullName;
    private readonly TestPlatform _platform = new();
    private readonly TestEnginePlatform _enginePlatform = new();
    private readonly TestUpdates _updates = new();
    private Harness _h = null!;
    private SettingsStore _settings = null!;
    private EngineController _engine = null!;
    private UpdateCoordinator _coordinator = null!;
    private FlyoutViewModel _vm = null!;

    public ValueTask InitializeAsync()
    {
        _h = new Harness();
        SampleData.Fill(_h.Server);
        _settings = new SettingsStore(Path.Combine(_directory, "settings.json"), NullLogger.Instance);
        _settings.Update(s => s with { Language = "pl" });
        _engine = new EngineController(_h.Store, _enginePlatform, NullLogger.Instance);
        _coordinator = new UpdateCoordinator(_updates, _settings, NullLogger.Instance);
        _vm = _platform.Run(() => new FlyoutViewModel(_h.Store, _engine, _settings, _coordinator, _platform, customEndpoint: false));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _vm.Dispose();
        await _h.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Lista_wyglada_jak_w_makiecie()
    {
        _settings.Update(s => s with { Pinned = ["minio"], CollapsedProjects = ["ml-lab"] });
        await OpenOnlineAsync();

        Assert.Equal(
            [
                "# Przypięte",
                "minio [On] minio/minio · działa od 5 godz. 9001→9001",
                "# Projekty Compose",
                "blog 1/2 [Mixed]",
                "  mail [Off] axllent/mailpit · zatrzymany 3 dni temu ",
                "  web [On] ghost:5 · działa od 20 min 2368→2368",
                "ml-lab 0/2 [Off]",
                "sklep 3/3 [On]",
                "  api [On] sklep-api:dev · działa od 2 godz. 8080→80",
                "  cache [On] redis:7 · działa od 2 godz. ",
                "  db [On] postgres:16 · działa od 2 godz. 5432→5432",
                "# Pojedyncze kontenery",
                "postgres-test [Off] postgres:16 · zakończony (kod 1) ",
            ],
            Describe());
        Assert.Equal("Działa · 5 z 9 kontenerów", _vm.StatusText);
        Assert.True(_vm.IsSearchVisible);
        Assert.Equal("Docker: 5 z 9 działa", _vm.TrayTooltip);
        Assert.Equal(AggregateStatus.Partial, _vm.TrayStatus);
    }

    [Fact]
    public async Task Przelacznik_uruchamia_a_wiersz_zostaje_ten_sam()
    {
        await OpenOnlineAsync();
        var row = Container("mail");

        _platform.Run(() => row.ToggleCommand.Execute(null));
        await UntilAsync(() => row is { IsOn: true, IsBusy: false });

        Assert.Same(row, Container("mail"));
        Assert.Equal("8025→8025", row.PortText);
        Assert.Equal(SwitchState.On, Project("blog").Switch);
        Assert.Equal("Kontener mail, działa", row.AutomationName);
    }

    [Fact]
    public async Task Folder_spoza_tego_komputera_daje_komunikat()
    {
        await OpenOnlineAsync();

        _platform.Run(() => Project("blog").OpenFolderCommand.Execute(null));

        Assert.Equal("Nie ma takiego folderu na tym komputerze", _vm.Alert?.Title);
        Assert.Equal(@"D:\projekty\blog", _vm.Alert?.Text);
    }

    [Fact]
    public async Task Blad_startu_pokazuje_zrozumialy_pasek_i_cofa_przelacznik()
    {
        await OpenOnlineAsync();
        var row = Container("postgres-test");

        _platform.Run(() => row.ToggleCommand.Execute(null));
        await UntilAsync(() => _vm.HasAlert);

        Assert.Equal("Nie udało się uruchomić „postgres-test”", _vm.Alert!.Title);
        Assert.Equal("Port 5432 jest już zajęty przez inny proces.", _vm.Alert.Text);
        await UntilAsync(() => row is { IsOn: false, IsBusy: false });
    }

    [Fact]
    public async Task Wyszukiwanie_rozwija_grupy_i_szuka_po_obrazie()
    {
        _settings.Update(s => s with { CollapsedProjects = ["sklep"] });
        await OpenOnlineAsync();

        _platform.Run(() => _vm.SearchText = "REDIS");
        Assert.Equal(["# Projekty Compose", "sklep 3/3 [On]", "  cache [On] redis:7 · działa od 2 godz. "], Describe());

        _platform.Run(() => _vm.SearchText = "nie ma takiego");
        Assert.True(_vm.HasNoResults);
    }

    [Fact]
    public async Task Ukryty_kontener_znika_z_listy_licznikow_i_stanu_ikony()
    {
        await OpenOnlineAsync();

        _platform.Run(() => Container("mail").HideCommand.Execute(null));
        await UntilAsync(() => _vm.StatusText == "Działa · 5 z 8 kontenerów");

        Assert.Equal("blog 1/1 [On]", Assert.Single(Describe(), r => r.StartsWith("blog", StringComparison.Ordinal)));
        Assert.Equal(AggregateStatus.Running, _vm.TrayStatus);

        _platform.Run(() => Assert.Single(_vm.Settings.Hidden).UnhideCommand.Execute(null));
        await UntilAsync(() => _vm.StatusText == "Działa · 5 z 9 kontenerów");
        Assert.False(_vm.Settings.HasHidden);
    }

    [Fact]
    public async Task Bez_zatrzymanych_zostaja_dzialajace_i_przypiete()
    {
        _settings.Update(s => s with { ShowStopped = false, Pinned = ["ml-lab/notebook"] });
        await OpenOnlineAsync();

        var rows = Describe();
        Assert.Contains(rows, r => r.StartsWith("ml-lab/notebook [Off]", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, r => r.Contains("postgres-test") || r.Contains("mail"));
    }

    [Fact]
    public async Task Klikniecie_przy_wylaczonym_silniku_trafia_do_kolejki_i_wykonuje_sie_po_starcie()
    {
        await OpenOnlineAsync();
        await _h.Server.DisposeAsync();
        await UntilAsync(() => _vm.IsMessagePage);

        Assert.Equal("Docker nie działa", _vm.Message!.Title);
        Assert.Equal("Ostatnio: 9 kontenerów, 3 projekty", _vm.LastKnownText);
        Assert.Equal("Docker nie działa · kliknij, aby uruchomić", _vm.TrayTooltip);

        _platform.Run(() => _vm.ToggleLastKnownCommand.Execute(null));
        Assert.True(_vm.IsListPage);
        Assert.All(_vm.Rows.OfType<ProjectRowViewModel>(), p => Assert.Equal(SwitchState.Off, p.Switch));

        _platform.Run(() => Project("sklep").ToggleCommand.Execute(null));
        await UntilAsync(() => _vm.IsStartingPage && _vm.HasQueue);
        Assert.Equal(("Uruchom projekt sklep", "api, cache, db"), (_vm.Queue[0].Title, _vm.Queue[0].Details));

        _h.Server = FakeDockerServer.OnPipe(_h.PipeName);
        _h.Server.Add(FakeContainer.Compose("sklep", "api", "sklep-api:dev", running: false));
        await UntilAsync(() => _vm.IsListPage && _vm.Rows.OfType<ContainerRowViewModel>().Any(c => c is { Name: "api", IsOn: true, IsBusy: false }));
        Assert.False(_vm.HasQueue);
    }

    [Fact]
    public async Task Zatrzymanie_dockera_pyta_o_dzialajace_kontenery()
    {
        await OpenOnlineAsync();

        _platform.Run(() => _vm.Execute(TrayCommand.StopEngine));
        Assert.Equal("Działa 5 kontenerów. Zatrzymać je i wyłączyć Dockera?", _vm.Confirmation!.Text);
        _platform.Run(_vm.HandleEscape);
        Assert.False(_vm.HasConfirmation);
        Assert.Empty(_enginePlatform.Calls);

        _platform.Run(() => _vm.Execute(TrayCommand.ReleaseMemory));
        Assert.Contains("wszystkie dystrybucje WSL", _vm.Confirmation!.Text);
        _platform.Run(() => _vm.Confirmation!.ConfirmCommand.Execute(null));
        await UntilAsync(() => _enginePlatform.Calls.Count == 2);
        Assert.Equal(["stop", "wsl"], _enginePlatform.Calls);
    }

    [Fact]
    public async Task Awaria_daje_powiadomienie_i_problem_na_ikonie()
    {
        await OpenOnlineAsync();

        _h.Server.Die(_h.Server.Find("minio"), 1);
        await UntilAsync(() => _platform.Notifications.Count > 0 && _vm.TrayStatus == AggregateStatus.Problem);

        Assert.Equal(["Kontener minio padł|Zakończył się nieoczekiwanie z kodem 1."], _platform.Notifications);
        Assert.Equal("Docker: 4 z 9 działa · 1 problem", _vm.TrayTooltip);

        _settings.Update(s => s with { NotifyOnCrash = false });
        _h.Server.Die(_h.Server.Find("blog-web-1"), 1);
        await UntilAsync(() => _vm.TrayTooltip.EndsWith("2 problemy", StringComparison.Ordinal));
        Assert.Single(_platform.Notifications);
    }

    [Fact]
    public async Task Zmiana_jezyka_dziala_od_razu()
    {
        await OpenOnlineAsync();

        _platform.Run(() => _vm.Settings.SelectedLanguage = _vm.Settings.Languages.Single(l => l.Value == "en"));

        await UntilAsync(() => _vm.StatusText == "Running · 5 of 9 containers");
        Assert.Equal("Settings", _vm.T.Settings);
        Assert.Contains("# Compose projects", Describe());
    }

    [Fact]
    public void Zajety_skrot_wraca_do_poprzedniego()
    {
        _platform.Taken.Add("Ctrl+Alt+K");
        var settings = _vm.Settings;

        settings.ChangeHotkeyCommand.Execute(null);
        settings.OnHotkeyPressed(HotkeyGesture.Parse("Ctrl+Alt+K"));
        Assert.True(settings.HasHotkeyError);
        Assert.Equal("Win+Shift+D", _platform.Hotkey);

        settings.OnHotkeyPressed(HotkeyGesture.Parse("Ctrl+Alt+J"));
        Assert.False(settings.IsCapturingHotkey);
        Assert.Equal("Ctrl+Alt+J", _settings.Current.Hotkey);
        Assert.Equal("Ctrl+Alt+J", _platform.Hotkey);
    }

    [Fact]
    public async Task Aktualizacja_pokazuje_sie_w_stopce()
    {
        await OpenOnlineAsync();
        _updates.Available = "0.2.0";

        await _coordinator.CheckAsync();
        await UntilAsync(() => _vm.HasUpdate);

        Assert.Equal("Dostępna wersja 0.2.0", _vm.UpdateText);
        Assert.NotNull(_settings.Current.LastUpdateCheck);
        _vm.ApplyUpdateCommand.Execute(null);
        Assert.True(_updates.Applied);
    }

    [Fact]
    public async Task Zamkniety_flyout_nie_przebudowuje_listy()
    {
        await OpenOnlineAsync();
        _platform.Run(_vm.OnClosed);
        var before = _vm.Rows.Count;

        _h.Server.Remove(_h.Server.Find("minio"));
        await UntilAsync(() => _vm.TrayTooltip == "Docker: 4 z 8 działa");
        Assert.Equal(before, _vm.Rows.Count);

        _platform.Run(_vm.OnOpened);
        Assert.Equal(before - 1, _vm.Rows.Count);
    }

    [Theory]
    [InlineData(1, "Ostatnio: 1 kontener, 1 projekt")]
    [InlineData(3, "Ostatnio: 3 kontenery, 3 projekty")]
    [InlineData(12, "Ostatnio: 12 kontenerów, 12 projektów")]
    [InlineData(22, "Ostatnio: 22 kontenery, 22 projekty")]
    public void Odmienia_liczebniki(int count, string expected) => Assert.Equal(expected, Texts.Polish.Grammar.LastKnown(count, count));

    [Theory]
    [InlineData("Ports are not available: exposing port TCP 0.0.0.0:5432 -> 127.0.0.1:0: listen tcp 0.0.0.0:5432: bind: Only one usage of each socket address", "Port 5432 jest już zajęty przez inny proces.")]
    [InlineData("failed to set up container networking: Bind for :::8080 failed: port is already allocated", "Port 8080 jest już zajęty przez inny proces.")]
    [InlineData("No such image: duch:latest", "No such image: duch:latest")]
    public void Tlumaczy_bledy_dockera(string message, string expected) => Assert.Equal(expected, DockerErrorText.Humanize(message, Texts.Polish));

    private async Task OpenOnlineAsync()
    {
        _platform.Run(_vm.OnOpened);
        await _h.StartOnlineAsync();
        await UntilAsync(() => _vm.Rows.Count > 0);
    }

    private ContainerRowViewModel Container(string name) => _vm.Rows.OfType<ContainerRowViewModel>().Single(r => r.Name == name);

    private ProjectRowViewModel Project(string name) => _vm.Rows.OfType<ProjectRowViewModel>().Single(r => r.Name == name);

    private List<string> Describe() => _platform.Run(() => _vm.Rows.Select(r => r switch
    {
        SectionRowViewModel s => "# " + s.Title,
        ProjectRowViewModel p => $"{p.Name} {p.CountText} [{p.Switch}]",
        ContainerRowViewModel c => $"{(c.IsNested ? "  " : "")}{c.Name} [{c.Switch}] {c.Subtitle} {c.PortText}",
        _ => "?",
    }).ToList());

    private async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow + Harness.Patience;
        while (!_platform.Run(condition))
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, $"Warunek nie spełnił się na czas. {_vm.StatusText}\n{string.Join('\n', Describe())}");
            await Task.Delay(10);
        }
    }

    /// <summary>Zamiast wątku interfejsu – blokada: akcje z Post i kod testu nigdy nie idą równocześnie.</summary>
    private sealed class TestPlatform : IPlatformServices
    {
        private readonly Lock _ui = new();

        public List<string> Notifications { get; } = [];

        public HashSet<string> Taken { get; } = [];

        public string Hotkey { get; private set; } = "Win+Shift+D";

        public bool SupportsGlobalHotkey => true;

        public void Post(Action action) => Task.Run(() => Run(action));

        public void Run(Action action)
        {
            lock (_ui)
            {
                action();
            }
        }

        public T Run<T>(Func<T> action)
        {
            lock (_ui)
            {
                return action();
            }
        }

        public bool RegisterHotkey(HotkeyGesture gesture)
        {
            if (Taken.Contains(gesture.ToString()))
            {
                Hotkey = "";
                return false;
            }

            Hotkey = gesture.ToString();
            return true;
        }

        public void Notify(string title, string text) => Notifications.Add($"{title}|{text}");

        public void OpenUrl(string url)
        {
        }

        public void OpenFolder(string path)
        {
        }

        public void ShowLogs(string containerName)
        {
        }

        public void CopyText(string text)
        {
        }

        public void SetAutostart(bool enabled)
        {
        }

        public void ShowFlyout()
        {
        }

        public void HideFlyout()
        {
        }

        public void Exit()
        {
        }
    }

    private sealed class TestEnginePlatform : IEnginePlatform
    {
        public List<string> Calls { get; } = [];

        public bool HasDockerDesktop => true;

        public bool CanControlEngine => true;

        public bool CanReleaseMemory => true;

        public Task<bool> StartEngineAsync(CancellationToken cancellationToken) => Record("start");

        public Task<bool> StopEngineAsync(CancellationToken cancellationToken) => Record("stop");

        public Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken) => Record("wsl");

        public bool OpenDockerDesktop() => true;

        private Task<bool> Record(string call)
        {
            lock (Calls)
            {
                Calls.Add(call);
            }

            return Task.FromResult(true);
        }
    }

    private sealed class TestUpdates : IUpdateService
    {
        public string? Available { get; set; }

        public bool Applied { get; private set; }

        public string CurrentVersion => "0.1.0";

        public bool IsSupported => true;

        public Task<string?> CheckAndDownloadAsync(bool includeBeta, CancellationToken cancellationToken) => Task.FromResult(Available);

        public void ApplyWhenClosed() => Applied = true;
    }
}
