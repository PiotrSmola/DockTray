namespace DockTray.Core.Engine;

/// <summary>Linux: Docker Desktop (usługa użytkownika) albo zwykły Docker Engine (usługa systemowa).</summary>
public sealed class LinuxEnginePlatform(IProcessRunner processes, bool customEndpoint) : IEnginePlatform
{
    private const string DesktopPath = "/opt/docker-desktop/bin/docker-desktop";

    private static readonly string[] EngineUnits =
        ["/usr/lib/systemd/system/docker.service", "/lib/systemd/system/docker.service", "/etc/systemd/system/docker.service"];

    // Usługa systemowa pyta o hasło w oknie polkit, więc użytkownik potrzebuje chwili.
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(2);

    public bool HasDockerDesktop => File.Exists(DesktopPath);

    public bool CanControlEngine => !customEndpoint && (HasDockerDesktop || EngineUnits.Any(File.Exists));

    public bool CanReleaseMemory => false;

    public Task<bool> StartEngineAsync(CancellationToken cancellationToken) => HasDockerDesktop
        ? SystemctlAsync(["--user", "start", "docker-desktop"], cancellationToken)
        : SystemctlAsync(["start", "docker.service"], cancellationToken);

    // docker.socket trzeba zatrzymać razem z usługą, inaczej pierwsze połączenie uruchomi silnik z powrotem.
    public Task<bool> StopEngineAsync(CancellationToken cancellationToken) => HasDockerDesktop
        ? SystemctlAsync(["--user", "stop", "docker-desktop"], cancellationToken)
        : SystemctlAsync(["stop", "docker.socket", "docker.service"], cancellationToken);

    public Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public bool OpenDockerDesktop() => HasDockerDesktop && processes.Launch(DesktopPath, []);

    private async Task<bool> SystemctlAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        (await processes.RunAsync("systemctl", arguments, CommandTimeout, cancellationToken).ConfigureAwait(false)).Success;
}
