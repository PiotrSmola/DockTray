using System.Collections.Concurrent;
using DockTray.Core.Engine;
using DockTray.Core.State;
using DockTray.FakeDocker;
using DockTray.Presentation.Localization;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockTray.Core.Tests;

/// <summary>Wyścigi między zdarzeniami, akcjami i zerwanym połączeniem.</summary>
public class RaceTests
{
    [Fact]
    public async Task Blad_odczytu_nie_zamraza_listy()
    {
        await using var h = new Harness();
        var a = h.Server.Add(new FakeContainer { Name = "a" });
        await h.StartOnlineAsync();

        h.Server.FailedInspects = 1;
        h.Server.Start(a);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        h.Server.Add(new FakeContainer { Name = "b", State = "running" }, announce: true);

        await h.UntilAsync(s => s.Engine == EngineState.Online && s.Containers.Length == 2 && s.Containers.All(c => c.IsActive));
    }

    [Fact]
    public async Task Awaria_po_restarcie_silnika_jest_zglaszana()
    {
        await using var h = new Harness();
        var a = h.Server.Add(new FakeContainer { Name = "a", State = "running" });
        await h.StartOnlineAsync();
        var crashes = new ConcurrentQueue<ContainerCrash>();
        h.Store.Crashed += crashes.Enqueue;

        // Zamykany silnik zatrzymuje kontenery, a restart: always podnosi je, zanim się połączymy.
        h.Server.Stop(a);
        await h.UntilAsync(s => !s.Containers[0].IsActive);
        await RestartServerAsync(h, a, () => (a.State, a.StartedAt) = ("running", DateTimeOffset.UtcNow));
        h.Server.Die(a, 1);

        await h.UntilAsync(s => s.Containers[0].HasFailed);
        Assert.Single(crashes);
    }

    [Fact]
    public async Task Po_przerwie_licza_sie_nowe_czasy_i_kody()
    {
        await using var h = new Harness();
        var a = h.Server.Add(new FakeContainer { Name = "a", State = "running", StartedAt = DateTimeOffset.UtcNow.AddHours(-5) });
        var b = h.Server.Add(new FakeContainer { Name = "b", ExitCode = 0 });
        await h.StartOnlineAsync();

        await RestartServerAsync(h, a, () =>
        {
            a.StartedAt = DateTimeOffset.UtcNow;
            (b.ExitCode, b.FinishedAt) = (1, DateTimeOffset.UtcNow);
            return b;
        });

        Assert.True(DateTimeOffset.UtcNow - h.Container("a").StartedAt < TimeSpan.FromMinutes(5));
        Assert.True(h.Container("b").HasFailed);
    }

    [Fact]
    public async Task Awaria_zaraz_po_starcie_nie_wyglada_na_zatrzymanie()
    {
        await using var h = new Harness();
        var a = h.Server.Add(new FakeContainer { Name = "a", ExitCode = 143 });
        await h.StartOnlineAsync();

        h.Server.Start(a);
        h.Server.Die(a, 1);

        await h.UntilAsync(s => s.Containers[0].ExitCode == 1);
        Assert.True(h.Container("a").HasFailed);
    }

    [Fact]
    public async Task Koniec_startu_projektu_nie_odblokowuje_innej_akcji()
    {
        await using var h = new Harness();
        var db = h.Server.Add(FakeContainer.Compose("p", "db", "x", running: false));
        var api = h.Server.Add(FakeContainer.Compose("p", "api", "x", running: false, dependsOn: "db:service_started:false"));
        api.StartDelay = TimeSpan.FromMilliseconds(500);
        await h.StartOnlineAsync();

        var start = h.Store.StartProjectAsync("p", TestContext.Current.CancellationToken);
        await h.UntilAsync(s => s.Containers.Single(c => c.Id == db.Id) is { State: RunState.Running, Pending: PendingOp.None });
        db.StopDelay = TimeSpan.FromSeconds(1.5);
        var stop = h.Store.StopContainerAsync(db.Id, TestContext.Current.CancellationToken);
        await start;

        Assert.False(stop.IsCompleted);
        Assert.Equal(PendingOp.Stopping, h.Container("p-db-1").Pending);
        await stop;
        Assert.Equal(PendingOp.None, h.Container("p-db-1").Pending);
    }

    [Fact]
    public async Task Zatrzymanie_z_kodem_1_ani_przez_chwile_nie_jest_awaria()
    {
        await using var h = new Harness();
        var a = h.Server.Add(new FakeContainer { Name = "a", State = "running" });
        h.Server.StopExitCode = 1;
        await h.StartOnlineAsync();
        var failed = false;
        h.Store.Changed += s => failed |= s.Containers[0].HasFailed;

        await h.Store.StopContainerAsync(a.Id, TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.False(h.Container("a").IsActive);
        Assert.False(failed);
    }

    [Fact]
    public async Task Nieudane_zadanie_przerywa_start_projektu()
    {
        await using var h = new Harness();
        h.Server.Add(new FakeContainer { Name = "p-migrate-1", ExitsAfterStartWith = 1, Labels = { ["com.docker.compose.project"] = "p", ["com.docker.compose.service"] = "migrate" } });
        h.Server.Add(FakeContainer.Compose("p", "api", "x", running: false, dependsOn: "migrate:service_completed_successfully:false"));
        await h.StartOnlineAsync();

        var failure = Assert.Single(await h.Store.StartProjectAsync("p", TestContext.Current.CancellationToken));

        Assert.Equal(new OperationFailure("p-api-1", "migrate", FailureKind.DependencyFailed), failure);
        Assert.False(h.Container("p-api-1").IsActive);
        Assert.Equal(PendingOp.None, h.Container("p-api-1").Pending);
        Assert.Equal("It depends on “migrate”, which exited with an error.", DockerErrorText.Humanize(failure, Texts.English));
    }

    [Fact]
    public async Task Start_w_trakcie_zatrzymywania_czeka_na_jego_koniec()
    {
        await using var h = new Harness();
        await h.StartOnlineAsync();
        var platform = new SlowPlatform(h);
        var engine = new EngineController(h.Store, platform, NullLogger.Instance, TimeSpan.FromSeconds(5));

        var stop = engine.StopAsync(releaseMemory: true, TestContext.Current.CancellationToken);
        await h.UntilAsync(s => s.Engine == EngineState.Offline);
        var start = engine.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(EngineOperation.Stopping, engine.Operation);
        platform.FinishStop.SetResult();

        Assert.Equal(EngineResult.Ok, await stop);
        Assert.Equal(EngineResult.Ok, await start);
        Assert.Equal(["stop", "wsl", "start"], platform.Calls);
        Assert.Equal(EngineOperation.None, engine.Operation);
    }

    [Fact]
    public async Task Po_zatrzymaniu_silnika_stan_od_razu_jest_offline()
    {
        await using var h = new Harness();
        await h.StartOnlineAsync();
        var platform = new SlowPlatform(h);
        platform.FinishStop.SetResult();

        await new EngineController(h.Store, platform, NullLogger.Instance).StopAsync(releaseMemory: false, TestContext.Current.CancellationToken);

        Assert.Equal(EngineState.Offline, h.Store.Current.Engine);
    }

    [Theory]
    [InlineData("failed to bind host port 0.0.0.0:8080/tcp: address already in use")]
    [InlineData("failed to bind host port for 0.0.0.0:8080:172.17.0.2:80/tcp: address already in use")]
    [InlineData("failed to bind host port [::]:8080/tcp: address already in use")]
    [InlineData("Bind for 0.0.0.0:8080 failed: port is already allocated")]
    public void Zajety_port_jest_rozpoznawany(string message) =>
        Assert.Equal("Port 8080 is already used by another process.", DockerErrorText.Humanize(message, Texts.English));

    [Fact]
    public async Task Program_w_tle_nie_zamienia_sukcesu_w_przekroczony_czas()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await new ProcessRunner(NullLogger.Instance).RunAsync("/bin/sh", ["-c", "sleep 5 & exit 0"], TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        Assert.True(result.Success);
    }

    private static async Task RestartServerAsync(Harness h, FakeContainer container, Func<object> duringGap)
    {
        await h.Server.DisposeAsync();
        await h.UntilAsync(s => s.Engine == EngineState.Offline);
        var second = duringGap() as FakeContainer;
        var server = FakeDockerServer.OnPipe(h.PipeName);
        h.Server = server;
        server.Add(container);
        if (second is not null)
        {
            server.Add(second);
        }

        await h.UntilAsync(s => s.Engine == EngineState.Online && s.Containers.Length == (second is null ? 1 : 2));
        while (server.EventSubscribers == 0)
        {
            await Task.Delay(5);
        }
    }

    private sealed class SlowPlatform(Harness h) : IEnginePlatform
    {
        public TaskCompletionSource FinishStop { get; } = new();

        public ConcurrentQueue<string> Calls { get; } = [];

        public bool HasDockerDesktop => true;

        public bool CanControlEngine => true;

        public bool CanReleaseMemory => true;

        public Task<bool> StartEngineAsync(CancellationToken cancellationToken)
        {
            Calls.Enqueue("start");
            h.Server = FakeDockerServer.OnPipe(h.PipeName);
            return Task.FromResult(true);
        }

        public async Task<bool> StopEngineAsync(CancellationToken cancellationToken)
        {
            Calls.Enqueue("stop");
            await h.Server.DisposeAsync();
            await FinishStop.Task;
            return true;
        }

        public Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken)
        {
            Calls.Enqueue("wsl");
            return Task.FromResult(true);
        }

        public bool OpenDockerDesktop() => true;
    }
}
