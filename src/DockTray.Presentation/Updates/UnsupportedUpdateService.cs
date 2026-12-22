using System.Reflection;

namespace DockTray.Presentation.Updates;

/// <summary>Kopia uruchomiona spoza instalatora: zna swoją wersję, ale się nie aktualizuje.</summary>
public sealed class UnsupportedUpdateService : IUpdateService
{
    public string CurrentVersion { get; } =
        typeof(UnsupportedUpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public bool IsSupported => false;

    public Task<string?> CheckAndDownloadAsync(bool includeBeta, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public void ApplyAndRestart()
    {
    }
}
