using DockTray.Core.Settings;
using Microsoft.Extensions.Logging;

namespace DockTray.Presentation.Updates;

public enum UpdateState
{
    Idle,
    Checking,
    UpToDate,
    Ready,
    Failed,
}

/// <summary>Sprawdza aktualizacje 30 s po starcie i potem raz na dobę.</summary>
public sealed class UpdateCoordinator : IDisposable
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IUpdateService _service;
    private readonly SettingsStore _settings;
    private readonly ILogger _logger;
    private readonly ITimer _timer;
    private int _checking;

    public UpdateCoordinator(IUpdateService service, SettingsStore settings, ILogger logger, TimeProvider? timeProvider = null)
    {
        _service = service;
        _settings = settings;
        _logger = logger;
        _timer = (timeProvider ?? TimeProvider.System).CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public event Action? Changed;

    public string CurrentVersion => _service.CurrentVersion;

    public bool IsSupported => _service.IsSupported;

    public UpdateState State { get; private set; }

    /// <summary>Pobrana wersja gotowa do instalacji.</summary>
    public string? ReadyVersion { get; private set; }

    public void Start()
    {
        if (_service.IsSupported)
        {
            _timer.Change(FirstCheck, Interval);
        }
    }

    public async Task CheckAsync()
    {
        if (!_service.IsSupported || Interlocked.Exchange(ref _checking, 1) == 1)
        {
            return;
        }

        try
        {
            SetState(UpdateState.Checking);
            var version = await _service.CheckAndDownloadAsync(_settings.Current.BetaUpdates, CancellationToken.None).ConfigureAwait(false);
            _settings.Update(s => s with { LastUpdateCheck = DateTimeOffset.Now });
            ReadyVersion = version ?? ReadyVersion;
            SetState(ReadyVersion is null ? UpdateState.UpToDate : UpdateState.Ready);
        }
        catch (Exception ex)
        {
            // Brak internetu nie jest błędem aplikacji; następna próba za dobę albo po kliknięciu.
            _logger.LogWarning("Nie udało się sprawdzić aktualizacji: {Message}", ex.Message);
            SetState(ReadyVersion is null ? UpdateState.Failed : UpdateState.Ready);
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
        }
    }

    public void ApplyAndRestart()
    {
        if (ReadyVersion is not null)
        {
            _service.ApplyAndRestart();
        }
    }

    public void Dispose() => _timer.Dispose();

    private void OnTimer(object? state)
    {
        if (_settings.Current.CheckForUpdates)
        {
            _ = CheckAsync();
        }
    }

    private void SetState(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
