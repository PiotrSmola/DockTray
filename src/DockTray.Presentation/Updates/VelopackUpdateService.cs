using System.Reflection;
using DockTray.Presentation.Settings;
using Velopack;
using Velopack.Sources;

namespace DockTray.Presentation.Updates;

/// <summary>Aktualizacje z GitHub Releases. W kopii uruchomionej spoza instalatora tylko podaje wersję.</summary>
public sealed class VelopackUpdateService : IUpdateService
{
    /// <summary>Folder albo adres z paczkami zamiast GitHuba – do testów instalatora.</summary>
    private const string SourceVariable = "DOCKTRAY_UPDATE_SOURCE";

    private readonly UpdateManager _manager = CreateManager(includeBeta: false);
    private VelopackAsset? _ready;

    public string CurrentVersion =>
        _manager.CurrentVersion?.ToString()
        ?? typeof(VelopackUpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    public bool IsSupported => _manager.IsInstalled;

    public async Task<string?> CheckAndDownloadAsync(bool includeBeta, CancellationToken cancellationToken)
    {
        var manager = CreateManager(includeBeta);
        if (await manager.CheckForUpdatesAsync().ConfigureAwait(false) is not { } update)
        {
            return null;
        }

        await manager.DownloadUpdatesAsync(update, null, cancellationToken).ConfigureAwait(false);
        _ready = update.TargetFullRelease;
        return _ready.Version.ToString();
    }

    public void ApplyWhenClosed()
    {
        if (_ready is not null)
        {
            _manager.WaitExitThenApplyUpdates(_ready, silent: false, restart: true);
        }
    }

    private static UpdateManager CreateManager(bool includeBeta) =>
        Environment.GetEnvironmentVariable(SourceVariable) is { Length: > 0 } source
            ? new UpdateManager(source)
            : new UpdateManager(new GithubSource(SettingsViewModel.RepositoryUrl, null, includeBeta));
}
