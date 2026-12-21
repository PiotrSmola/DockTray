using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace DockTray.Core.Engine;

/// <summary>Docker Desktop na Windows: CLI <c>docker desktop</c>, a gdy go nie ma – sam plik exe.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsEnginePlatform(IProcessRunner processes, bool customEndpoint) : IEnginePlatform
{
    private const string RegistryKey = @"SOFTWARE\Docker Inc.\Docker Desktop";
    private const string ProcessName = "Docker Desktop";

    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(15);

    // Sprawdzane za każdym razem: użytkownik mógł zainstalować Docker Desktop, gdy DockTray już działał.
    public bool HasDockerDesktop => FindDesktopExe() is not null;

    // Własny DOCKER_HOST to najczęściej silnik w WSL bez Docker Desktop – nie wiemy, jak nim sterować.
    public bool CanControlEngine => !customEndpoint && HasDockerDesktop;

    public bool CanReleaseMemory => CanControlEngine;

    public async Task<bool> StartEngineAsync(CancellationToken cancellationToken)
    {
        var result = await processes.RunAsync(FindCli(), ["desktop", "start", "--detach"], CommandTimeout, cancellationToken).ConfigureAwait(false);
        return result.Success || OpenDockerDesktop();
    }

    public async Task<bool> StopEngineAsync(CancellationToken cancellationToken)
    {
        var result = await processes.RunAsync(FindCli(), ["desktop", "stop"], StopTimeout, cancellationToken).ConfigureAwait(false);
        return result.Success || await CloseDesktopProcessAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken) =>
        (await processes.RunAsync(
            Path.Combine(Environment.SystemDirectory, "wsl.exe"),
            ["--shutdown"],
            CommandTimeout,
            cancellationToken).ConfigureAwait(false)).Success;

    public bool OpenDockerDesktop() => FindDesktopExe() is { } path && processes.Launch(path, []);

    private static async Task<bool> CloseDesktopProcessAsync(CancellationToken cancellationToken)
    {
        var running = Process.GetProcessesByName(ProcessName);
        foreach (var process in running)
        {
            using (process)
            {
                try
                {
                    process.CloseMainWindow();
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    limit.CancelAfter(CloseTimeout);
                    await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // Proces zakończył się w międzyczasie.
                }
            }
        }

        return running.Length > 0;
    }

    private static string FindCli()
    {
        if (FindDesktopExe() is { } desktop)
        {
            var bundled = Path.Combine(Path.GetDirectoryName(desktop)!, "resources", "bin", "docker.exe");
            if (File.Exists(bundled))
            {
                return bundled;
            }
        }

        return "docker.exe";
    }

    private static string? FindDesktopExe()
    {
        const string exe = "Docker Desktop.exe";

        using var key = Registry.LocalMachine.OpenSubKey(RegistryKey);
        string?[] candidates =
        [
            key?.GetValue("AppPath") as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker"),

            // Instalacja dla jednego użytkownika (bez uprawnień administratora).
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DockerDesktop"),
        ];

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var path = candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? candidate : Path.Combine(candidate, exe);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
