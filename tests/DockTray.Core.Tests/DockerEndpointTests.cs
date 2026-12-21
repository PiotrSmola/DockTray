using DockTray.Core.Docker;

namespace DockTray.Core.Tests;

public class DockerEndpointTests
{
    [Theory]
    [InlineData("npipe:////./pipe/docker_engine", "docker_engine")]
    [InlineData("npipe:////./pipe/docker_engine_wsl", "docker_engine_wsl")]
    [InlineData(@"npipe://\\.\pipe\wlasny", "wlasny")]
    [InlineData("NPIPE:////./PIPE/Nazwa", "Nazwa")]
    public void Odczytuje_nazwe_pipea(string host, string expected)
    {
        var endpoint = DockerEndpoint.Parse(host);

        Assert.Equal(DockerEndpointKind.NamedPipe, endpoint.Kind);
        Assert.Equal([expected], endpoint.Addresses);
        Assert.True(endpoint.IsCustom);
    }

    [Fact]
    public void Odczytuje_gniazdo_unixowe()
    {
        var endpoint = DockerEndpoint.Parse("unix:///run/user/1000/docker.sock");

        Assert.Equal(DockerEndpointKind.UnixSocket, endpoint.Kind);
        Assert.Equal(["/run/user/1000/docker.sock"], endpoint.Addresses);
    }

    [Theory]
    [InlineData("tcp://192.168.0.10:2375")]
    [InlineData("ssh://user@host")]
    [InlineData("npipe:////./pipe/")]
    [InlineData("unix://wzgledna/sciezka")]
    [InlineData("bzdura")]
    public void Odrzuca_nieobslugiwane_adresy(string host) =>
        Assert.Equal(DockerEndpointKind.Unsupported, DockerEndpoint.Parse(host).Kind);

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Bez_zmiennej_uzywa_adresu_domyslnego(string? host)
    {
        var endpoint = DockerEndpoint.Parse(host);

        Assert.False(endpoint.IsCustom);
        Assert.Equal(OperatingSystem.IsWindows() ? DockerEndpointKind.NamedPipe : DockerEndpointKind.UnixSocket, endpoint.Kind);
    }
}
