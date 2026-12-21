using DockTray.Core.Docker;
using DockTray.Core.State;
using DockTray.FakeDocker;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockTray.Core.Tests;

/// <summary>Fałszywy silnik, prawdziwy klient i magazyn stanu z krótkimi odstępami.</summary>
internal sealed class Harness : IAsyncDisposable
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    public static readonly ContainerStoreOptions FastOptions = new()
    {
        Debounce = TimeSpan.FromMilliseconds(30),
        OfflinePing = TimeSpan.FromMilliseconds(100),
        StartingPing = TimeSpan.FromMilliseconds(50),
        Backoff = [TimeSpan.FromMilliseconds(50)],
        DependencyTimeout = TimeSpan.FromSeconds(3),
    };

    public Harness(bool startServer = true)
    {
        PipeName = "docktray_test_" + Guid.NewGuid().ToString("N")[..12];
        if (startServer)
        {
            Server = FakeDockerServer.OnPipe(PipeName);
        }

        Client = new DockerApiClient(new DockerEndpoint(DockerEndpointKind.NamedPipe, [PipeName], true), TimeSpan.FromSeconds(2));
        Store = new ContainerStore(Client, NullLogger.Instance, FastOptions);
    }

    public string PipeName { get; }

    public FakeDockerServer Server { get; set; } = null!;

    public DockerApiClient Client { get; }

    public ContainerStore Store { get; }

    public async Task<StoreSnapshot> StartOnlineAsync()
    {
        Store.Start();
        await UntilAsync(s => s.Engine == EngineState.Online);

        // Zdarzenia wysłane przed subskrypcją też dotrą (since), ale test ma badać zwykłą ścieżkę.
        while (Server.EventSubscribers == 0)
        {
            await Task.Delay(5);
        }

        return Store.Current;
    }

    public async Task UntilAsync(Func<StoreSnapshot, bool> condition) =>
        Assert.True(await Store.WaitUntilAsync(condition, Patience), "Stan nie zmienił się na czas: " + Describe());

    public ContainerInfo Container(string name) => Store.Current.Containers.Single(c => c.Name == name);

    public async ValueTask DisposeAsync()
    {
        await Store.DisposeAsync();
        Client.Dispose();
        if (Server is not null)
        {
            await Server.DisposeAsync();
        }
    }

    private string Describe() =>
        Store.Current.Engine + " " + string.Join(", ", Store.Current.Containers.Select(c => $"{c.Name}={c.State}/{c.Health}/{c.Pending}/{c.ExitCode}"));
}

internal static class Make
{
    public static ContainerInfo Container(
        string name,
        RunState state = RunState.Running,
        string? project = null,
        string? dependsOn = null,
        int? exitCode = null,
        HealthState health = HealthState.None,
        DateTimeOffset? finishedAt = null) => new()
        {
            Id = "id-" + name,
            Name = name,
            Image = "obraz",
            State = state,
            Health = health,
            ExitCode = exitCode,
            FinishedAt = finishedAt,
            ComposeProject = project,
            ComposeService = project is null ? null : name,
            DependsOn = ContainerMapper.ParseDependsOn(dependsOn),
        };
}
