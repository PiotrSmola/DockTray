namespace DockTray.Core.Docker;

public enum DockerEndpointKind
{
    NamedPipe,
    UnixSocket,

    /// <summary>DOCKER_HOST wskazuje na tcp://, ssh:// itp. – poza zakresem MVP.</summary>
    Unsupported,
}

/// <summary>Adres lokalnego silnika Dockera: named pipe (Windows) albo gniazdo unixowe (macOS, Linux).</summary>
/// <param name="Kind">Rodzaj połączenia.</param>
/// <param name="Addresses">Nazwa pipe'a albo ścieżki gniazd w kolejności sprawdzania.</param>
/// <param name="IsCustom">Czy adres pochodzi ze zmiennej DOCKER_HOST.</param>
public sealed record DockerEndpoint(DockerEndpointKind Kind, IReadOnlyList<string> Addresses, bool IsCustom)
{
    public const string DefaultPipeName = "docker_engine";

    public static DockerEndpoint FromEnvironment() => Parse(Environment.GetEnvironmentVariable("DOCKER_HOST"));

    public static DockerEndpoint Parse(string? dockerHost)
    {
        if (string.IsNullOrWhiteSpace(dockerHost))
        {
            return Default();
        }

        var host = dockerHost.Trim();

        if (host.StartsWith("npipe:", StringComparison.OrdinalIgnoreCase))
        {
            // Poprawne zapisy: npipe:////./pipe/nazwa oraz npipe://\\.\pipe\nazwa
            var path = host["npipe:".Length..].Replace('\\', '/').TrimStart('/');
            const string prefix = "./pipe/";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && path.Length > prefix.Length)
            {
                return new DockerEndpoint(DockerEndpointKind.NamedPipe, [path[prefix.Length..]], IsCustom: true);
            }
        }
        else if (host.StartsWith("unix://", StringComparison.OrdinalIgnoreCase))
        {
            var path = host["unix://".Length..];
            if (path.StartsWith('/'))
            {
                return new DockerEndpoint(DockerEndpointKind.UnixSocket, [path], IsCustom: true);
            }
        }

        return new DockerEndpoint(DockerEndpointKind.Unsupported, [host], IsCustom: true);
    }

    private static DockerEndpoint Default()
    {
        if (OperatingSystem.IsWindows())
        {
            return new DockerEndpoint(DockerEndpointKind.NamedPipe, [DefaultPipeName], IsCustom: false);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var paths = new List<string> { "/var/run/docker.sock" };

        if (OperatingSystem.IsMacOS())
        {
            paths.Add(Path.Combine(home, ".docker/run/docker.sock"));
        }
        else
        {
            paths.Add(Path.Combine(home, ".docker/desktop/docker.sock"));
            if (Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtimeDir)
            {
                paths.Add(Path.Combine(runtimeDir, "docker.sock"));
            }
        }

        return new DockerEndpoint(DockerEndpointKind.UnixSocket, paths, IsCustom: false);
    }
}
