using DockTray.Core.State;
using Microsoft.Extensions.Logging;

namespace DockTray.Core.Engine;

public enum EngineOperation
{
    None,
    Starting,
    Stopping,
}

public enum EngineResult
{
    Ok,

    /// <summary>Nie udało się wywołać polecenia (np. brak Docker Desktop).</summary>
    CommandFailed,

    /// <summary>Polecenie poszło, ale silnik nie odpowiedział w 2 minuty.</summary>
    TimedOut,
}

/// <summary>Akcja czekająca, aż silnik wstanie, np. „uruchom projekt sklep”.</summary>
/// <param name="Key">Klucz kontenera albo nazwa projektu.</param>
public sealed record QueuedAction(bool IsProject, string Key, string DisplayName, string Details);

/// <summary>Uruchamia i zatrzymuje silnik Dockera oraz kolejkuje akcje kliknięte, gdy silnik nie działa.</summary>
public sealed class EngineController
{
    public static readonly TimeSpan DefaultStartTimeout = TimeSpan.FromMinutes(2);

    private readonly ContainerStore _store;
    private readonly IEnginePlatform _platform;
    private readonly ILogger _logger;
    private readonly TimeSpan _startTimeout;
    private readonly Lock _gate = new();
    private readonly List<QueuedAction> _queue = [];
    private Task<EngineResult>? _start;
    private TaskCompletionSource? _stop;
    private EngineOperation _operation;

    public EngineController(ContainerStore store, IEnginePlatform platform, ILogger logger, TimeSpan? startTimeout = null)
    {
        _store = store;
        _platform = platform;
        _logger = logger;
        _startTimeout = startTimeout ?? DefaultStartTimeout;
        _store.Changed += OnStoreChanged;
    }

    /// <summary>Zmieniła się kolejka albo trwająca operacja.</summary>
    public event Action? Changed;

    /// <summary>Akcja z kolejki się nie powiodła.</summary>
    public event Action<IReadOnlyList<OperationFailure>>? QueuedActionFailed;

    public IEnginePlatform Platform => _platform;

    public EngineOperation Operation
    {
        get
        {
            lock (_gate)
            {
                return _operation;
            }
        }
    }

    /// <summary>Kiedy zlecono start; <c>null</c>, gdy silnik nie startuje z naszej inicjatywy.</summary>
    public DateTimeOffset? StartRequestedAt { get; private set; }

    public IReadOnlyList<QueuedAction> Queue
    {
        get
        {
            lock (_gate)
            {
                return [.. _queue];
            }
        }
    }

    /// <summary>Uruchamia silnik i czeka, aż odpowie. W trakcie startu dołącza do trwającego, a w trakcie zatrzymywania czeka na jego koniec.</summary>
    public Task<EngineResult> StartAsync(CancellationToken cancellationToken = default)
    {
        // Odczyt poza blokadą: ContainerStore woła nas pod swoją, więc odwrotna kolejność groziłaby zakleszczeniem.
        var engine = _store.Current.Engine;

        lock (_gate)
        {
            if (_start is { IsCompleted: false })
            {
                return _start;
            }

            if (_stop is null)
            {
                if (engine == EngineState.Online)
                {
                    return Task.FromResult(EngineResult.Ok);
                }

                _operation = EngineOperation.Starting;
                StartRequestedAt = DateTimeOffset.UtcNow;
            }

            var stop = _stop?.Task ?? Task.CompletedTask;
            _start = Task.Run(() => StartCoreAsync(stop, cancellationToken), CancellationToken.None);
        }

        Changed?.Invoke();
        return _start;
    }

    /// <summary>Zatrzymuje silnik; z <paramref name="releaseMemory"/> także całe WSL.</summary>
    public async Task<EngineResult> StopAsync(bool releaseMemory, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_operation != EngineOperation.None || _start is { IsCompleted: false })
            {
                return EngineResult.CommandFailed;
            }

            _operation = EngineOperation.Stopping;
            _stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _queue.Clear();
        }

        Changed?.Invoke();
        try
        {
            var stopped = _store.Current.Engine is EngineState.Offline
                || await _platform.StopEngineAsync(cancellationToken).ConfigureAwait(false);

            if (releaseMemory)
            {
                // WSL wyłączamy nawet po nieudanym stopie: i tak zabierze silnik ze sobą, a o to prosił użytkownik.
                stopped = await _platform.ReleaseMemoryAsync(cancellationToken).ConfigureAwait(false);
            }

            if (!stopped)
            {
                _store.Reconnect();
                return EngineResult.CommandFailed;
            }

            _store.SetEngineStopped();
            return EngineResult.Ok;
        }
        finally
        {
            TaskCompletionSource? stop;
            lock (_gate)
            {
                stop = _stop;
                _stop = null;
            }

            SetOperation(EngineOperation.None);
            stop?.SetResult();
        }
    }

    /// <summary>Dodaje akcję do kolejki i uruchamia silnik. Ta sama akcja nie trafia do kolejki dwa razy.</summary>
    public Task<EngineResult> EnqueueAsync(QueuedAction action, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_queue.Any(q => q.IsProject == action.IsProject && q.Key == action.Key))
            {
                _queue.Add(action);
            }
        }

        Changed?.Invoke();

        // Silnik mógł wstać między kliknięciem a dodaniem do kolejki.
        OnStoreChanged(_store.Current);
        return StartAsync(cancellationToken);
    }

    public void Cancel(QueuedAction action)
    {
        lock (_gate)
        {
            _queue.Remove(action);
        }

        Changed?.Invoke();
    }

    private async Task<EngineResult> StartCoreAsync(Task stop, CancellationToken cancellationToken)
    {
        var result = EngineResult.CommandFailed;
        try
        {
            await stop.ConfigureAwait(false);
            StartRequestedAt ??= DateTimeOffset.UtcNow;
            SetOperation(EngineOperation.Starting);

            _logger.LogInformation("Uruchamianie silnika Dockera.");
            _store.SetEngineStarting(true);

            if (await _platform.StartEngineAsync(cancellationToken).ConfigureAwait(false))
            {
                result = await _store.WaitUntilAsync(s => s.Engine == EngineState.Online, _startTimeout, cancellationToken).ConfigureAwait(false)
                    ? EngineResult.Ok
                    : EngineResult.TimedOut;
            }
        }
        finally
        {
            _logger.LogInformation("Uruchamianie silnika: {Result}.", result);
            if (result != EngineResult.Ok)
            {
                lock (_gate)
                {
                    _queue.Clear();
                }

                _store.SetEngineStarting(false);
            }

            StartRequestedAt = null;
            SetOperation(EngineOperation.None);

            // Silnik, którego nie udało się zatrzymać, jest cały czas Online i nie zgłosi zmiany stanu.
            OnStoreChanged(_store.Current);
        }

        return result;
    }

    private void OnStoreChanged(StoreSnapshot snapshot)
    {
        if (snapshot.Engine != EngineState.Online)
        {
            return;
        }

        List<QueuedAction> ready;
        lock (_gate)
        {
            if (_queue.Count == 0 || _operation == EngineOperation.Stopping)
            {
                return;
            }

            ready = [.. _queue];
            _queue.Clear();
        }

        _ = Task.Run(() => RunQueueAsync(ready));
    }

    private async Task RunQueueAsync(List<QueuedAction> actions)
    {
        Changed?.Invoke();
        foreach (var action in actions)
        {
            _logger.LogInformation("Akcja z kolejki: {Name}.", action.DisplayName);

            // ID mogło się zmienić, dlatego kontener szukamy po kluczu dopiero teraz.
            var failures = action.IsProject
                ? await _store.StartProjectAsync(action.Key).ConfigureAwait(false)
                : _store.Current.Containers.FirstOrDefault(c => c.Key == action.Key) is { } container
                    ? await _store.StartContainerAsync(container.Id).ConfigureAwait(false)
                    : [];

            if (failures.Count > 0)
            {
                QueuedActionFailed?.Invoke(failures);
            }
        }
    }

    private void SetOperation(EngineOperation operation)
    {
        lock (_gate)
        {
            _operation = operation;
        }

        Changed?.Invoke();
    }
}
