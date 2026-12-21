using DockTray.Core.Engine;
using DockTray.Core.State;
using DockTray.FakeDocker;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockTray.Core.Tests;

public class EngineControllerTests
{
    [Fact]
    public async Task Klikniety_kontener_czeka_na_silnik_i_startuje()
    {
        await using var h = new Harness(startServer: false);
        FakeContainer container = null!;
        var platform = new FakePlatform(async () =>
        {
            await Task.Delay(200);
            h.Server = FakeDockerServer.OnPipe(h.PipeName);
            container = h.Server.Add(new FakeContainer { Name = "api" });
        });
        var engine = new EngineController(h.Store, platform, NullLogger.Instance);
        h.Store.Start();
        await h.UntilAsync(s => s.Engine == EngineState.Offline);

        var start = engine.EnqueueAsync(new QueuedAction(false, "api", "api", ""));
        await engine.EnqueueAsync(new QueuedAction(false, "api", "api", "")).WaitAsync(Harness.Patience);

        Assert.Equal(EngineResult.Ok, await start);
        await h.UntilAsync(s => s.Containers.Any(c => c is { Name: "api", State: RunState.Running }));
        Assert.Empty(engine.Queue);
        Assert.Equal(1, platform.Starts);
        Assert.Equal(EngineOperation.None, engine.Operation);
    }

    [Fact]
    public async Task Silnik_ktory_nie_wstal_daje_timeout_i_czysci_kolejke()
    {
        await using var h = new Harness(startServer: false);
        var engine = new EngineController(h.Store, new FakePlatform(() => Task.CompletedTask), NullLogger.Instance, TimeSpan.FromMilliseconds(300));
        h.Store.Start();
        await h.UntilAsync(s => s.Engine == EngineState.Offline);

        var start = engine.EnqueueAsync(new QueuedAction(true, "sklep", "sklep", "api, db"));
        await h.UntilAsync(s => s.Engine == EngineState.Starting);

        Assert.Equal(EngineResult.TimedOut, await start);
        Assert.Equal(EngineState.Offline, h.Store.Current.Engine);
        Assert.Empty(engine.Queue);
    }

    [Fact]
    public async Task Anulowana_akcja_nie_startuje()
    {
        await using var h = new Harness(startServer: false);
        var engine = new EngineController(h.Store, new FakePlatform(() => Task.CompletedTask), NullLogger.Instance);
        h.Store.Start();
        await h.UntilAsync(s => s.Engine == EngineState.Offline);

        var action = new QueuedAction(false, "api", "api", "");
        _ = engine.EnqueueAsync(action);
        engine.Cancel(action);
        h.Server = FakeDockerServer.OnPipe(h.PipeName);
        h.Server.Add(new FakeContainer { Name = "api" });
        await h.UntilAsync(s => s.Engine == EngineState.Online);
        await Task.Delay(100);

        Assert.Equal(RunState.Exited, h.Container("api").State);
    }

    [Fact]
    public async Task Zwolnienie_ram_wylacza_wsl_po_zatrzymaniu_dockera()
    {
        await using var h = new Harness();
        await h.StartOnlineAsync();
        var platform = new FakePlatform(() => Task.CompletedTask);
        var engine = new EngineController(h.Store, platform, NullLogger.Instance);

        Assert.Equal(EngineResult.Ok, await engine.StopAsync(releaseMemory: true));

        Assert.Equal(["stop", "wsl"], platform.Calls);
    }

    private sealed class FakePlatform(Func<Task> onStart) : IEnginePlatform
    {
        public List<string> Calls { get; } = [];

        public int Starts { get; private set; }

        public bool HasDockerDesktop => true;

        public bool CanControlEngine => true;

        public bool CanReleaseMemory => true;

        public Task<bool> StartEngineAsync(CancellationToken cancellationToken)
        {
            Starts++;
            _ = onStart();
            return Task.FromResult(true);
        }

        public Task<bool> StopEngineAsync(CancellationToken cancellationToken)
        {
            Calls.Add("stop");
            return Task.FromResult(true);
        }

        public Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken)
        {
            Calls.Add("wsl");
            return Task.FromResult(true);
        }

        public bool OpenDockerDesktop() => true;
    }
}
