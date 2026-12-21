using System.Net;
using DockTray.Core.Docker;
using DockTray.FakeDocker;

namespace DockTray.Core.Tests;

public class DockerApiClientTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Listuje_kontenery_przez_wersjonowana_sciezke()
    {
        await using var h = new Harness();
        SampleData.Fill(h.Server);

        await h.Client.PingAsync(None);
        var version = await h.Client.GetVersionAsync(None);
        var containers = await h.Client.ListContainersAsync(None);

        Assert.Equal("1.51", version.ApiVersion);
        Assert.Equal(9, containers.Count);
        Assert.Contains("GET /containers/json", h.Server.Requests);
    }

    [Fact]
    public async Task Status_304_przy_starcie_i_stopie_to_sukces()
    {
        await using var h = new Harness();
        var running = h.Server.Add(new FakeContainer { Name = "a", State = "running" });
        var stopped = h.Server.Add(new FakeContainer { Name = "b" });

        await h.Client.StartContainerAsync(running.Id, None);
        await h.Client.StopContainerAsync(stopped.Id, 10, None);
    }

    [Fact]
    public async Task Blad_ma_tresc_message_z_odpowiedzi()
    {
        await using var h = new Harness();
        var container = h.Server.Add(new FakeContainer { Name = "a", StartError = "port is already allocated" });

        var ex = await Assert.ThrowsAsync<DockerApiException>(() => h.Client.StartContainerAsync(container.Id, None));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.Equal("port is already allocated", ex.Message);
    }

    [Fact]
    public async Task Brak_pipea_to_offline_a_nie_dowolny_wyjatek()
    {
        await using var h = new Harness(startServer: false);

        var ex = await Assert.ThrowsAsync<DockerConnectionException>(() => h.Client.PingAsync(None));

        Assert.Equal(DockerConnectionFailure.Offline, ex.Failure);
    }

    [Fact]
    public async Task Brak_odpowiedzi_konczy_sie_po_limicie_czasu()
    {
        await using var h = new Harness();
        h.Server.Hang = true;

        var ex = await Assert.ThrowsAsync<DockerConnectionException>(() => h.Client.PingAsync(None));

        Assert.Equal(DockerConnectionFailure.Offline, ex.Failure);
    }

    [Fact]
    public async Task Dziala_przez_gniazdo_unixowe()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dt-{Guid.NewGuid():N}.sock");
        await using var server = FakeDockerServer.OnSocket(path);
        server.Add(new FakeContainer { Name = "a" });
        using var client = new DockerApiClient(new DockerEndpoint(DockerEndpointKind.UnixSocket, ["/nie/ma/takiego.sock", path], false));

        Assert.Single(await client.ListContainersAsync(None));
    }

    [Theory]
    [InlineData("""{"Type":"container","Action":"health_status: unhealthy","Actor":{"ID":"abc","Attributes":{"name":"api"}}}""", "health_status", null)]
    [InlineData("""{"Type":"container","Action":"die","Actor":{"ID":"abc","Attributes":{"name":"api","exitCode":"137"}}}""", "die", 137)]
    public void Odczytuje_zdarzenie(string json, string action, int? exitCode)
    {
        var parsed = DockerApiClient.ParseEvent(json);

        Assert.NotNull(parsed);
        Assert.Equal("abc", parsed.ContainerId);
        Assert.Equal("api", parsed.ContainerName);
        Assert.Equal(action, parsed.Action);
        Assert.Equal(exitCode, parsed.ExitCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ucięty")]
    [InlineData("""{"Type":"container"}""")]
    public void Pomija_smieci_w_strumieniu(string line) => Assert.Null(DockerApiClient.ParseEvent(line));
}
