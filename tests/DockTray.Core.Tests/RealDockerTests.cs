using System.Diagnostics;
using DockTray.Core.Docker;
using DockTray.Core.State;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockTray.Core.Tests;

/// <summary>Wymagają działającego Dockera z obrazem <c>alpine</c>. W CI pomijane filtrem <c>Category!=Docker</c>.</summary>
[Trait("Category", "Docker")]
public class RealDockerTests
{
    [Fact]
    public async Task Start_stop_i_awaria_prawdziwego_kontenera()
    {
        var name = "docktray-test-" + Guid.NewGuid().ToString("N")[..8];
        await Docker("create", "--name", name, "--health-cmd", "true", "--health-interval", "1s", "alpine", "sleep", "infinity");
        try
        {
            using var client = new DockerApiClient(DockerEndpoint.FromEnvironment());
            await using var store = new ContainerStore(client, NullLogger.Instance);
            store.StopTimeoutSeconds = 1;
            var crashes = new List<ContainerCrash>();
            store.Crashed += crashes.Add;
            store.Start();
            ContainerInfo? Find(StoreSnapshot s) => s.Containers.FirstOrDefault(c => c.Name == name);
            async Task Until(Func<ContainerInfo?, bool> condition) =>
                Assert.True(await store.WaitUntilAsync(s => condition(Find(s)), TimeSpan.FromSeconds(15)), Find(store.Current)?.ToString());

            await Until(c => c is { State: RunState.Created });
            Assert.Empty(await store.StartContainerAsync(Find(store.Current)!.Id));
            await Until(c => c is { State: RunState.Running, Health: HealthState.Healthy });

            Assert.Empty(await store.StopContainerAsync(Find(store.Current)!.Id));
            await Until(c => c is { State: RunState.Exited, ExitCode: 137, HasFailed: false });

            // Zmiana z terminala musi dotrzeć przez /events w mniej niż sekundę.
            await Docker("start", name);
            var watch = Stopwatch.StartNew();
            await Until(c => c is { State: RunState.Running });
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"Aktualizacja trwała {watch.Elapsed}.");
            await Task.Delay(500);
            Assert.Empty(crashes);

            await Docker("rm", "-f", name);
            await Until(c => c is null);
        }
        finally
        {
            await Docker("rm", "-f", name);
        }
    }

    private static async Task Docker(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        await process.WaitForExitAsync();
    }
}
