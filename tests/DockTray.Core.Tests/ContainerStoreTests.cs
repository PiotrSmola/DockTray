using DockTray.Core.State;
using DockTray.FakeDocker;

namespace DockTray.Core.Tests;

public class ContainerStoreTests
{
    [Fact]
    public async Task Po_starcie_buduje_migawke_z_makiety()
    {
        await using var h = new Harness();
        SampleData.Fill(h.Server);

        var snapshot = await h.StartOnlineAsync();

        Assert.Equal(9, snapshot.Containers.Length);
        Assert.Equal(AggregateStatus.Partial, snapshot.Aggregate);
        Assert.Equal([new PortBinding(8080, 80, "tcp")], h.Container("sklep-api-1").Ports);
        Assert.Equal("sklep/api", h.Container("sklep-api-1").Key);
        Assert.True(h.Container("postgres-test").HasFailed);
    }

    [Fact]
    public async Task Zdarzenia_start_i_die_zmieniaja_stan_bez_odpytywania()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a" });
        await h.StartOnlineAsync();

        h.Server.Start(container);
        await h.UntilAsync(s => s.Containers[0].State == RunState.Running);

        h.Server.Die(container, 3);
        await h.UntilAsync(s => s.Containers[0] is { State: RunState.Exited, ExitCode: 3, HasFailed: true });

        Assert.Equal(AggregateStatus.Problem, h.Store.Current.Aggregate);
        Assert.Single(h.Server.Requests, r => r == "GET /containers/json");
    }

    [Fact]
    public async Task Create_i_destroy_przeladowuja_liste()
    {
        await using var h = new Harness();
        await h.StartOnlineAsync();

        var container = h.Server.Add(new FakeContainer { Name = "nowy", State = "created" }, announce: true);
        await h.UntilAsync(s => s.Containers.Length == 1);

        h.Server.Remove(container);
        await h.UntilAsync(s => s.Containers.IsEmpty);
    }

    [Fact]
    public async Task Seria_zdarzen_laczy_sie_w_jedno_odswiezenie()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a" });
        await h.StartOnlineAsync();

        for (var i = 0; i < 20; i++)
        {
            h.Server.Emit(container, "health_status: healthy");
        }

        h.Server.Start(container);
        await h.UntilAsync(s => s.Containers[0].State == RunState.Running);

        Assert.InRange(h.Server.Requests.Count(r => r == $"GET /containers/{container.Id}/json"), 1, 3);
    }

    [Fact]
    public async Task Zdarzenia_healthcheckow_nie_budza_aplikacji()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a", State = "running" });
        await h.StartOnlineAsync();
        var before = h.Server.Requests.Count;

        h.Server.Emit(container, "exec_create: sh -c pg_isready");
        h.Server.Emit(container, "exec_start: sh -c pg_isready");
        h.Server.Emit(container, "exec_die");
        await Task.Delay(200);

        Assert.Equal(before, h.Server.Requests.Count);
    }

    [Fact]
    public async Task Health_status_trafia_do_migawki()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a", State = "running", Health = "healthy" });
        await h.StartOnlineAsync();
        Assert.Equal(HealthState.Healthy, h.Store.Current.Containers[0].Health);

        h.Server.SetHealth(container, "unhealthy");

        await h.UntilAsync(s => s.Containers[0].Health == HealthState.Unhealthy && s.Aggregate == AggregateStatus.Problem);
    }

    [Fact]
    public async Task Po_zerwaniu_strumienia_laczy_sie_i_nadrabia_luke()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a" });
        await h.StartOnlineAsync();
        var states = new List<EngineState>();
        h.Store.Changed += s => states.Add(s.Engine);

        // Zmiana bez zdarzenia, czyli w chwili, gdy nikt nie słuchał.
        container.State = "running";
        h.Server.DropConnections();

        await h.UntilAsync(s => s.Containers[0].State == RunState.Running);
        Assert.DoesNotContain(EngineState.Offline, states);
    }

    [Fact]
    public async Task Bez_silnika_przechodzi_w_offline_a_potem_wraca()
    {
        await using var h = new Harness();
        h.Server.Add(new FakeContainer { Name = "a" });
        await h.StartOnlineAsync();

        await h.Server.DisposeAsync();
        await h.UntilAsync(s => s.Engine == EngineState.Offline);

        // Ostatnio znane kontenery zostają, żeby dało się je włączyć przy wyłączonym silniku.
        Assert.Single(h.Store.Current.Containers);

        h.Server = FakeDockerServer.OnPipe(h.PipeName);
        await h.UntilAsync(s => s.Engine == EngineState.Online && s.Containers.IsEmpty);
    }

    [Fact]
    public async Task Piecset_na_ping_oznacza_uruchamianie()
    {
        await using var h = new Harness();
        h.Server.FailWithStatus = 503;
        h.Store.Start();
        await h.UntilAsync(s => s.Engine == EngineState.Starting);

        h.Server.FailWithStatus = null;
        await h.UntilAsync(s => s.Engine == EngineState.Online);
    }

    [Fact]
    public async Task Windows_containers_i_stare_api_sa_nieobslugiwane()
    {
        await using var h = new Harness();
        h.Server.Os = "windows";
        h.Store.Start();
        await h.UntilAsync(s => s is { Engine: EngineState.Unsupported, UnsupportedReason: UnsupportedReason.WindowsContainers });

        h.Server.Os = "linux";
        h.Server.ApiVersion = "1.40";
        await h.UntilAsync(s => s is { UnsupportedReason: UnsupportedReason.ApiTooOld, Version: "1.40" });

        h.Server.ApiVersion = "1.41";
        await h.UntilAsync(s => s is { Engine: EngineState.Online, UnsupportedReason: UnsupportedReason.None });
    }

    [Fact]
    public async Task Start_pokazuje_pending_i_konczy_sie_stanem_running()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a", StartDelay = TimeSpan.FromMilliseconds(150) });
        await h.StartOnlineAsync();

        var start = h.Store.StartContainerAsync(container.Id);
        Assert.Equal(PendingOp.Starting, h.Store.Current.Containers[0].Pending);

        // Drugie kliknięcie w trakcie operacji nic nie robi.
        Assert.Empty(await h.Store.StartContainerAsync(container.Id));
        Assert.Empty(await start);

        Assert.Equal((RunState.Running, PendingOp.None), (h.Store.Current.Containers[0].State, h.Store.Current.Containers[0].Pending));
        Assert.Single(h.Server.Requests, r => r.StartsWith("POST", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nieudany_start_oddaje_komunikat_i_cofa_przelacznik()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "db", StartError = "port is already allocated" });
        await h.StartOnlineAsync();

        var failure = Assert.Single(await h.Store.StartContainerAsync(container.Id));

        Assert.Equal(new OperationFailure("db", "port is already allocated"), failure);
        Assert.Equal((RunState.Exited, PendingOp.None), (h.Store.Current.Containers[0].State, h.Store.Current.Containers[0].Pending));
    }

    [Fact]
    public async Task Klikniecie_w_usuniety_kontener_usuwa_wiersz_bez_bledu()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a" });
        await h.StartOnlineAsync();
        h.Server.Remove(container, announce: false);

        Assert.Empty(await h.Store.StartContainerAsync(container.Id));
        Assert.Empty(h.Store.Current.Containers);
    }

    [Fact]
    public async Task Projekt_startuje_po_kolei_i_czeka_na_zdrowa_baze()
    {
        await using var h = new Harness();
        var api = h.Server.Add(FakeContainer.Compose("p", "api", "api", false, "db:service_healthy:false"));
        var db = h.Server.Add(new FakeContainer
        {
            Name = "p-db-1",
            HealthyAfter = TimeSpan.FromMilliseconds(300),
            Labels = { ["com.docker.compose.project"] = "p", ["com.docker.compose.service"] = "db" },
        });
        await h.StartOnlineAsync();

        Assert.Empty(await h.Store.StartProjectAsync("p"));

        Assert.True(api.StartedAt - db.StartedAt >= TimeSpan.FromMilliseconds(250), "api nie poczekało na bazę");
        Assert.Equal(AggregateStatus.Running, h.Store.Current.Aggregate);
    }

    [Fact]
    public async Task Projekt_czesciowy_uruchamia_tylko_brakujace()
    {
        await using var h = new Harness();
        SampleData.Fill(h.Server);
        await h.StartOnlineAsync();

        await h.Store.StartProjectAsync("blog");

        var started = Assert.Single(h.Server.Requests, r => r.EndsWith("/start", StringComparison.Ordinal));
        Assert.Contains(h.Server.Find("blog-mail-1").Id, started);
    }

    [Fact]
    public async Task Awaria_bazy_przerywa_start_projektu()
    {
        await using var h = new Harness();
        var api = h.Server.Add(FakeContainer.Compose("p", "api", "api", false, "db:service_started:false"));
        h.Server.Add(FakeContainer.Compose("p", "db", "db", false)).StartError = "zajęty port";
        await h.StartOnlineAsync();

        Assert.Equal("p-db-1", Assert.Single(await h.Store.StartProjectAsync("p")).ContainerName);
        Assert.Equal("exited", api.State);
        Assert.All(h.Store.Current.Containers, c => Assert.Equal(PendingOp.None, c.Pending));
    }

    [Fact]
    public async Task Projekt_zatrzymuje_sie_rownolegle()
    {
        await using var h = new Harness();
        SampleData.Fill(h.Server);
        await h.StartOnlineAsync();

        var started = DateTimeOffset.UtcNow;
        await h.Store.StopProjectAsync("sklep");

        Assert.True(DateTimeOffset.UtcNow - started < TimeSpan.FromSeconds(1.8), "3 × 0,7 s poszło po kolei");
        Assert.All(h.Store.Current.Containers.Where(c => c.ComposeProject == "sklep"), c => Assert.Equal(RunState.Exited, c.State));
    }

    [Fact]
    public async Task Powiadamia_o_awarii_ale_nie_o_celowym_zatrzymaniu()
    {
        await using var h = new Harness();
        var stopped = h.Server.Add(new FakeContainer { Name = "zatrzymany", State = "running" });
        var crashed = h.Server.Add(new FakeContainer { Name = "awaria", State = "running" });
        var crashes = new List<ContainerCrash>();
        h.Store.Crashed += crashes.Add;
        await h.StartOnlineAsync();

        h.Server.Stop(stopped, exitCode: 2);
        h.Server.Die(crashed, 1);
        await h.UntilAsync(s => s.Containers.All(c => c.State == RunState.Exited));

        // Pętla awarii nie zasypuje powiadomieniami.
        h.Server.Start(crashed);
        h.Server.Die(crashed, 1);
        await Task.Delay(200);

        Assert.Equal([new ContainerCrash("awaria", 1)], crashes);
        Assert.False(h.Container("zatrzymany").HasFailed);
        Assert.True(h.Container("awaria").HasFailed);
    }

    [Fact]
    public async Task Wymuszony_reconnect_otwiera_nowy_strumien()
    {
        await using var h = new Harness();
        await h.StartOnlineAsync();

        h.Store.Reconnect();

        var deadline = DateTimeOffset.UtcNow + Harness.Patience;
        while (h.Server.Requests.Count(r => r == "GET /events") < 2)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "Brak drugiego strumienia zdarzeń.");
            await Task.Delay(10);
        }
    }
}
