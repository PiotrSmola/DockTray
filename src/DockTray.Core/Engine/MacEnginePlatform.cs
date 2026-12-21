namespace DockTray.Core.Engine;

/// <summary>Docker Desktop na macOS.</summary>
public sealed class MacEnginePlatform(IProcessRunner processes, bool customEndpoint) : IEnginePlatform
{
    private const string AppPath = "/Applications/Docker.app";

    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(90);

    public bool HasDockerDesktop => Directory.Exists(AppPath);

    public bool CanControlEngine => !customEndpoint && HasDockerDesktop;

    // Maszyna wirtualna oddaje pamięć po zatrzymaniu Docker Desktop, nie ma czego dodatkowo wyłączać.
    public bool CanReleaseMemory => false;

    public async Task<bool> StartEngineAsync(CancellationToken cancellationToken)
    {
        var result = await processes.RunAsync(FindCli(), ["desktop", "start", "--detach"], CommandTimeout, cancellationToken).ConfigureAwait(false);
        return result.Success
            || (await processes.RunAsync("/usr/bin/open", ["-g", "-j", "-a", AppPath], CommandTimeout, cancellationToken).ConfigureAwait(false)).Success;
    }

    public async Task<bool> StopEngineAsync(CancellationToken cancellationToken)
    {
        var result = await processes.RunAsync(FindCli(), ["desktop", "stop"], StopTimeout, cancellationToken).ConfigureAwait(false);
        return result.Success
            || (await processes.RunAsync("/usr/bin/osascript", ["-e", "quit app \"Docker\""], CommandTimeout, cancellationToken).ConfigureAwait(false)).Success;
    }

    public Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public bool OpenDockerDesktop() => HasDockerDesktop && processes.Launch("/usr/bin/open", ["-a", AppPath]);

    // Aplikacje uruchomione z Findera nie dostają PATH z powłoki, więc szukamy w znanych miejscach.
    private static string FindCli() =>
        new[]
        {
            AppPath + "/Contents/Resources/bin/docker",
            "/usr/local/bin/docker",
            "/opt/homebrew/bin/docker",
        }.FirstOrDefault(File.Exists) ?? "docker";
}
