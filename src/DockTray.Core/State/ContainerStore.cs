using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Threading.Channels;
using DockTray.Core.Docker;
using Microsoft.Extensions.Logging;

namespace DockTray.Core.State;

/// <summary>Kontener zakończył się błędem bez udziału użytkownika.</summary>
public sealed record ContainerCrash(string Name, int ExitCode);

public enum FailureKind
{
    /// <summary>Docker odmówił; powód jest w treści.</summary>
    Rejected,

    NotResponding,

    /// <summary>Usługa, na którą kontener czekał, zakończyła się błędem. Jej nazwa jest w treści.</summary>
    DependencyFailed,
}

/// <summary>Kontener, którego nie udało się uruchomić albo zatrzymać, z komunikatem Dockera.</summary>
public sealed record OperationFailure(string ContainerName, string Message, FailureKind Kind = FailureKind.Rejected);

/// <summary>
/// Jedyne źródło prawdy o kontenerach. Trzyma niemutowalną migawkę i podmienia ją w całości.
/// W stanie Online nie ma żadnego odpytywania – stan zmieniają tylko zdarzenia z Dockera i własne akcje.
/// </summary>
public sealed class ContainerStore : IAsyncDisposable
{
    public static readonly Version MinimumApiVersion = new(1, 41);

    private readonly IDockerClient _client;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly ContainerStoreOptions _options;

    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly SemaphoreSlim _wake = new(0, 1);

    // Odczyty z Dockera idą po kolei, żeby starsza odpowiedź nie nadpisała nowszej.
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly ITimer _problemExpiry;

    // Poniższe pola chroni _gate.
    private readonly Dictionary<string, PendingOp> _pending = [];
    private readonly HashSet<string> _stoppedOnPurpose = [];
    private readonly Dictionary<string, DateTimeOffset> _lastCrash = [];
    private StoreSnapshot _current = StoreSnapshot.Empty;
    private CancellationTokenSource? _session;
    private bool _engineStarting;

    private Task? _loop;

    public ContainerStore(IDockerClient client, ILogger logger, ContainerStoreOptions? options = null, TimeProvider? timeProvider = null)
    {
        _client = client;
        _logger = logger;
        _options = options ?? new ContainerStoreOptions();
        _time = timeProvider ?? TimeProvider.System;
        _problemExpiry = _time.CreateTimer(_ => Publish(s => s), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Nowa migawka. Wywoływane na wątku roboczym; obsługa nie może blokować.</summary>
    public event Action<StoreSnapshot>? Changed;

    /// <summary>Kontener padł sam z siebie. Najwyżej raz na 10 minut dla jednego kontenera.</summary>
    public event Action<ContainerCrash>? Crashed;

    public StoreSnapshot Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>Ile sekund Docker czeka przed wymuszeniem zatrzymania.</summary>
    public int StopTimeoutSeconds { get; set; } = 10;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_shutdown.Token));

    /// <summary>Natychmiast łączy się od nowa, np. po wybudzeniu komputera, gdy stare połączenie jest martwe.</summary>
    public void Reconnect()
    {
        lock (_gate)
        {
            _session?.Cancel();
        }

        Wake();
    }

    /// <summary>Użytkownik zatrzymał silnik, więc nie ma na co czekać jak przy przypadkowym zerwaniu połączenia.</summary>
    public void SetEngineStopped()
    {
        lock (_gate)
        {
            Publish(s => s with { Engine = EngineState.Offline });
            Reconnect();
        }
    }

    /// <summary>
    /// Włącza albo wyłącza stan „silnik startuje”: częstszy ping i <see cref="EngineState.Starting"/> zamiast Offline.
    /// Stan wyłącza się sam, gdy silnik odpowie.
    /// </summary>
    public void SetEngineStarting(bool starting)
    {
        lock (_gate)
        {
            _engineStarting = starting && _current.Engine != EngineState.Online;
            if (_engineStarting)
            {
                Publish(s => s with { Engine = EngineState.Starting });
            }
            else if (_current.Engine == EngineState.Starting)
            {
                Publish(s => s with { Engine = EngineState.Offline });
            }
        }

        Wake();
    }

    public Task<IReadOnlyList<OperationFailure>> StartContainerAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync([id], PendingOp.Starting, StartOneAsync, cancellationToken);

    public Task<IReadOnlyList<OperationFailure>> StopContainerAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync([id], PendingOp.Stopping, StopOneAsync, cancellationToken);

    public Task<IReadOnlyList<OperationFailure>> RestartContainerAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync(
            [id],
            PendingOp.Restarting,
            (containerId, ct) => _client.RestartContainerAsync(containerId, StopTimeoutSeconds, ct),
            cancellationToken);

    /// <summary>Uruchamia brakujące kontenery projektu w kolejności <c>depends_on</c>.</summary>
    public async Task<IReadOnlyList<OperationFailure>> StartProjectAsync(string projectName, CancellationToken cancellationToken = default)
    {
        var project = FindProject(projectName);
        if (project is null)
        {
            return [];
        }

        // W częściowo działającym projekcie nie powtarzamy zadań, które już się poprawnie wykonały (np. migracji bazy).
        var skipFinished = project.State == GroupState.Partial;
        var claimed = Claim(
            project.Containers.Where(c => !c.IsActive && !(skipFinished && IsCompletedDependency(c, project))).Select(c => c.Id),
            PendingOp.Starting);

        // Każdy kontener zwalnia jego własna akcja. Na końcu zostają te, do których nie doszło.
        var waiting = new ConcurrentDictionary<string, bool>(claimed.Select(id => KeyValuePair.Create(id, true)));
        var failures = new List<OperationFailure>();
        try
        {
            foreach (var wave in ComposeGrouper.StartOrder(project.Containers))
            {
                var results = await Task.WhenAll(wave
                    .Where(c => claimed.Contains(c.Id))
                    .Select(async c =>
                    {
                        if (await WaitForDependenciesAsync(c, projectName, cancellationToken).ConfigureAwait(false) is { } failedService)
                        {
                            return new OperationFailure(c.Name, failedService, FailureKind.DependencyFailed);
                        }

                        waiting.TryRemove(c.Id, out _);
                        return await ExecuteAsync(c.Id, StartOneAsync, cancellationToken).ConfigureAwait(false);
                    })).ConfigureAwait(false);

                failures.AddRange(results.OfType<OperationFailure>());
                if (failures.Count > 0)
                {
                    // Usługi zależne od tej, która nie wstała, i tak by się wywróciły.
                    break;
                }
            }
        }
        finally
        {
            Release(waiting.Keys);
        }

        return failures;
    }

    public Task<IReadOnlyList<OperationFailure>> StopProjectAsync(string projectName, CancellationToken cancellationToken = default) =>
        RunAsync(
            [.. (FindProject(projectName)?.Containers ?? []).Where(c => c.IsActive).Select(c => c.Id)],
            PendingOp.Stopping,
            StopOneAsync,
            cancellationToken);

    /// <summary>Czeka, aż migawka spełni warunek. Zwraca <c>false</c> po upływie czasu.</summary>
    public async Task<bool> WaitUntilAsync(Func<StoreSnapshot, bool> condition, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var met = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(StoreSnapshot snapshot)
        {
            if (condition(snapshot))
            {
                met.TrySetResult();
            }
        }

        Changed += Check;
        try
        {
            Check(Current);
            await met.Task.WaitAsync(timeout, _time, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            Changed -= Check;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdown.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await _problemExpiry.DisposeAsync().ConfigureAwait(false);
        _shutdown.Dispose();
    }

    // ---------- Pętla połączenia ----------

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var failures = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (_gate)
            {
                _session = session;
            }

            TimeSpan delay;
            try
            {
                await FollowEngineAsync(() => failures = 0, session.Token).ConfigureAwait(false);
                delay = TimeSpan.Zero;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException) when (session.IsCancellationRequested)
            {
                _logger.LogInformation("Wymuszone ponowne połączenie z Dockerem.");
                failures = 0;
                continue;
            }
            // Pętla musi przeżyć każdy błąd – inaczej ikona na zawsze pokazywałaby stary stan.
            catch (Exception ex)
            {
                delay = HandleFailure(ex, failures++);
            }
            finally
            {
                lock (_gate)
                {
                    _session = null;
                }
            }

            Task pause = _wake.WaitAsync(delay, cancellationToken);
            await pause.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task FollowEngineAsync(Action onOnline, CancellationToken cancellationToken)
    {
        var ping = await _client.PingAsync(cancellationToken).ConfigureAwait(false);
        var version = await _client.GetVersionAsync(cancellationToken).ConfigureAwait(false);
        ThrowIfUnsupported(version);

        await ReloadAsync(EngineState.Online, version.Version, cancellationToken).ConfigureAwait(false);

        // since = chwila sprzed pobrania listy, żeby nie zgubić zdarzeń między listą a subskrypcją.
        var events = await _client.OpenEventsAsync(ping.ServerTime, cancellationToken).ConfigureAwait(false);
        onOnline();
        _logger.LogInformation("Połączono z Dockerem {Version} (API {ApiVersion}).", version.Version, version.ApiVersion);

        await ProcessEventsAsync(events, cancellationToken).ConfigureAwait(false);
        throw new DockerConnectionException(DockerConnectionFailure.Offline, "Docker zamknął strumień zdarzeń.");
    }

    private static void ThrowIfUnsupported(VersionResponse version)
    {
        if (string.Equals(version.Os, "windows", StringComparison.OrdinalIgnoreCase))
        {
            throw new UnsupportedEngineException(UnsupportedReason.WindowsContainers, version.Version);
        }

        if (Version.TryParse(version.ApiVersion, out var api) && api < MinimumApiVersion)
        {
            throw new UnsupportedEngineException(UnsupportedReason.ApiTooOld, version.ApiVersion);
        }
    }

    /// <summary>Ustawia stan po nieudanej próbie i zwraca przerwę przed następną.</summary>
    private TimeSpan HandleFailure(Exception exception, int previousFailures)
    {
        lock (_gate)
        {
            // Krótkie zerwanie strumienia nie powinno mrugać całym interfejsem. Pierwsze "zerwanie" to nie próba połączenia,
            // więc Offline ogłaszamy dopiero po FailuresBeforeOffline nieudanych próbach po nim.
            if (_current.Engine == EngineState.Online
                && exception is DockerConnectionException { Failure: DockerConnectionFailure.Offline } or DockerApiException
                && previousFailures < _options.FailuresBeforeOffline)
            {
                _logger.LogInformation("Utracono połączenie z Dockerem: {Message}", exception.Message);
                return _options.Backoff[Math.Min(previousFailures, _options.Backoff.Count - 1)];
            }

            var (state, reason, version) = exception switch
            {
                UnsupportedEngineException unsupported => (EngineState.Unsupported, unsupported.Reason, unsupported.Version),
                DockerConnectionException { Failure: DockerConnectionFailure.AccessDenied } => (EngineState.AccessDenied, UnsupportedReason.None, null),
                DockerConnectionException { Failure: DockerConnectionFailure.UnsupportedEndpoint } => (EngineState.Unsupported, UnsupportedReason.RemoteHost, null),

                // Pipe już jest, ale silnik za nim jeszcze wstaje – Docker Desktop odpowiada wtedy kodem 5xx.
                DockerApiException { StatusCode: >= HttpStatusCode.InternalServerError } => (EngineState.Starting, UnsupportedReason.None, null),
                _ => (_engineStarting ? EngineState.Starting : EngineState.Offline, UnsupportedReason.None, (string?)null),
            };

            if (_current.Engine != state || _current.UnsupportedReason != reason)
            {
                _logger.LogInformation("Silnik Dockera: {State} ({Message})", state, exception.Message);
                if (exception is not (DockerConnectionException or DockerApiException or UnsupportedEngineException))
                {
                    _logger.LogError(exception, "Nieoczekiwany błąd pętli połączenia.");
                }

                Publish(s => s with { Engine = state, UnsupportedReason = reason, Version = version });
            }

            return state == EngineState.Starting ? _options.StartingPing : _options.OfflinePing;
        }
    }

    // ---------- Zdarzenia ----------

    private async Task ProcessEventsAsync(IAsyncEnumerable<DockerEvent> events, CancellationToken cancellationToken)
    {
        var queue = Channel.CreateUnbounded<DockerEvent>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pump = PumpAsync(events, queue.Writer, stop.Token);

        try
        {
            var batch = new List<DockerEvent>();
            while (await queue.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                await Task.Delay(_options.Debounce, _time, cancellationToken).ConfigureAwait(false);

                batch.Clear();
                while (queue.Reader.TryRead(out var item))
                {
                    batch.Add(item);
                }

                await ApplyEventsAsync(batch, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            // Po błędzie w obsłudze zdarzeń strumień wciąż działa i sam się nie skończy.
            await stop.CancelAsync().ConfigureAwait(false);
            await pump.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private static async Task PumpAsync(IAsyncEnumerable<DockerEvent> events, ChannelWriter<DockerEvent> writer, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var item in events.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                writer.TryWrite(item);
            }

            writer.Complete();
        }
        // Błąd przechodzi przez kanał do pętli, która go obsługuje.
        catch (Exception ex)
        {
            writer.Complete(ex is IOException and not DockerConnectionException
                ? new DockerConnectionException(DockerConnectionFailure.Offline, ex.Message, ex)
                : ex);
        }
    }

    private async Task ApplyEventsAsync(List<DockerEvent> batch, CancellationToken cancellationToken)
    {
        var reload = false;
        var changed = new HashSet<string>();
        var crashes = new List<ContainerCrash>();

        lock (_gate)
        {
            foreach (var item in batch)
            {
                switch (item.Action)
                {
                    case "create":
                        reload = true;
                        continue;

                    case "destroy":
                        reload = true;
                        _stoppedOnPurpose.Remove(item.ContainerId);
                        _lastCrash.Remove(item.ContainerId);
                        continue;

                    case "kill" when IsStopSignal(item.Signal):
                    case "stop":
                        _stoppedOnPurpose.Add(item.ContainerId);
                        break;

                    case "start":
                        _stoppedOnPurpose.Remove(item.ContainerId);
                        break;

                    case "die" when item.ExitCode is not (null or 0)
                        && !_stoppedOnPurpose.Contains(item.ContainerId)
                        && ShouldReportCrash(item.ContainerId):
                        crashes.Add(new ContainerCrash(item.ContainerName ?? item.ContainerId[..Math.Min(12, item.ContainerId.Length)], item.ExitCode.Value));
                        break;
                }

                changed.Add(item.ContainerId);
            }
        }

        _logger.LogDebug("Zdarzenia: {Events}", string.Join(", ", batch.Select(e => $"{e.ContainerName}:{e.Action}")));

        if (reload)
        {
            await ReloadAsync(EngineState.Online, null, cancellationToken).ConfigureAwait(false);
        }

        await RefreshAsync(changed, cancellationToken).ConfigureAwait(false);

        foreach (var crash in crashes)
        {
            Crashed?.Invoke(crash);
        }
    }

    // SIGHUP, SIGUSR1 i SIGUSR2 zwykle każą usłudze przeładować konfigurację, a nie się zakończyć.
    private static bool IsStopSignal(int? signal) => signal is not (1 or 10 or 12);

    // Kontener z restart: always, który pada w pętli, nie może zasypać użytkownika powiadomieniami.
    private bool ShouldReportCrash(string id)
    {
        var now = _time.GetUtcNow();
        if (_lastCrash.TryGetValue(id, out var last) && now - last < AggregateStatusCalculator.ProblemWindow)
        {
            return false;
        }

        _lastCrash[id] = now;
        return true;
    }

    // ---------- Odczyt z Dockera ----------

    private async Task ReloadAsync(EngineState engine, string? version, CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var list = await _client.ListContainersAsync(cancellationToken).ConfigureAwait(false);
            var now = _time.GetUtcNow();

            lock (_gate)
            {
                _engineStarting = false;
                var isNewConnection = version is not null;
                if (isNewConnection)
                {
                    // Zdarzenie start mogło przepaść razem z połączeniem.
                    _stoppedOnPurpose.ExceptWith(list.Where(dto => ContainerMapper.FromSummary(dto, now).IsActive).Select(dto => dto.Id));
                }

                var previous = _current.Containers.ToDictionary(c => c.Id);
                Publish(s => s with
                {
                    Engine = engine,
                    UnsupportedReason = UnsupportedReason.None,
                    Version = version ?? s.Version,
                    Containers = [.. list.Select(dto => Merge(ContainerMapper.FromSummary(dto, now), previous.GetValueOrDefault(dto.Id), isNewConnection))],
                });
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>
    /// Lista zna czasy tylko w przybliżeniu, więc dokładniejsze dane z wcześniejszego odczytu zostają.
    /// Po ponownym połączeniu już nie: w przerwie kontener mógł się zakończyć i wystartować od nowa.
    /// </summary>
    private ContainerInfo Merge(ContainerInfo fresh, ContainerInfo? previous, bool isNewConnection)
    {
        if (previous is not null && fresh.Ports.IsEmpty)
        {
            fresh = fresh with { Ports = previous.Ports };
        }

        if (!isNewConnection && previous is not null && previous.IsActive == fresh.IsActive && previous.State == fresh.State)
        {
            return fresh with
            {
                StartedAt = previous.StartedAt ?? fresh.StartedAt,
                FinishedAt = previous.FinishedAt ?? fresh.FinishedAt,
                ExitCode = previous.ExitCode ?? fresh.ExitCode,
                StoppedOnPurpose = previous.StoppedOnPurpose,
            };
        }

        return fresh.IsActive || !_stoppedOnPurpose.Contains(fresh.Id) ? fresh : fresh with { StoppedOnPurpose = true };
    }

    private async Task RefreshAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return;
        }

        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var results = await Task.WhenAll(ids.Select(id => InspectOrNullAsync(id, cancellationToken))).ConfigureAwait(false);

            lock (_gate)
            {
                var containers = _current.Containers.ToList();
                foreach (var (id, dto) in results)
                {
                    var index = containers.FindIndex(c => c.Id == id);
                    if (dto is null)
                    {
                        if (index >= 0)
                        {
                            containers.RemoveAt(index);
                        }

                        continue;
                    }

                    bool? onPurpose = _stoppedOnPurpose.Contains(id) ? true
                        : _lastCrash.ContainsKey(id) ? false
                        : index >= 0 && !containers[index].IsActive ? containers[index].StoppedOnPurpose
                        : null;

                    var updated = ContainerMapper.FromInspect(dto, onPurpose);
                    if (index >= 0)
                    {
                        containers[index] = updated;
                    }
                    else
                    {
                        containers.Add(updated);
                    }
                }

                Publish(s => s with { Containers = [.. containers] });
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<(string Id, ContainerInspectResponse? Dto)> InspectOrNullAsync(string id, CancellationToken cancellationToken)
    {
        try
        {
            return (id, await _client.InspectContainerAsync(id, cancellationToken).ConfigureAwait(false));
        }
        catch (DockerApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return (id, null);
        }
    }

    // ---------- Akcje ----------

    private Task StartOneAsync(string id, CancellationToken cancellationToken) => _client.StartContainerAsync(id, cancellationToken);

    private async Task StopOneAsync(string id, CancellationToken cancellationToken)
    {
        // Przed żądaniem, bo odpowiedź bywa szybsza niż zdarzenie kill, a kod wyjścia 1 wyglądałby na awarię.
        lock (_gate)
        {
            _stoppedOnPurpose.Add(id);
        }

        try
        {
            await _client.StopContainerAsync(id, StopTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                _stoppedOnPurpose.Remove(id);
            }

            throw;
        }
    }

    private async Task<IReadOnlyList<OperationFailure>> RunAsync(
        IReadOnlyCollection<string> ids,
        PendingOp operation,
        Func<string, CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        var results = await Task.WhenAll(Claim(ids, operation).Select(id => ExecuteAsync(id, action, cancellationToken))).ConfigureAwait(false);
        return [.. results.OfType<OperationFailure>()];
    }

    /// <summary>Wykonuje akcję na zajętym kontenerze i go zwalnia.</summary>
    private async Task<OperationFailure?> ExecuteAsync(string id, Func<string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        var name = Current.Containers.FirstOrDefault(c => c.Id == id)?.Name ?? id;
        OperationFailure? failure = null;
        try
        {
            try
            {
                await action(id, cancellationToken).ConfigureAwait(false);
            }
            catch (DockerApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound && !Exists(ex))
            {
                // Kontener zniknął między wyświetleniem a kliknięciem. Odświeżenie niżej usunie wiersz.
                _logger.LogInformation("Kontener {Name} już nie istnieje.", name);
            }
            catch (Exception ex) when (ex is DockerApiException or DockerConnectionException)
            {
                _logger.LogWarning("Operacja na kontenerze {Name} nie powiodła się: {Message}", name, ex.Message);
                failure = new OperationFailure(name, ex.Message, ex is DockerConnectionException ? FailureKind.NotResponding : FailureKind.Rejected);
            }

            try
            {
                // Odczyt od razu po akcji: przełącznik nie czeka na zdarzenie, a po błędzie wraca do prawdziwego stanu.
                await RefreshAsync([id], cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DockerApiException or DockerConnectionException)
            {
                _logger.LogDebug("Nie udało się odświeżyć kontenera {Name}: {Message}", name, ex.Message);
            }

            return failure;
        }
        finally
        {
            Release([id]);
        }

        // Start zwraca 404 także wtedy, gdy brakuje obrazu lub sieci – to jest błąd do pokazania.
        static bool Exists(DockerApiException ex) => !ex.Message.Contains("No such container", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Oznacza kontenery jako zajęte. Zwraca tylko te, na których nic się jeszcze nie działo.</summary>
    private HashSet<string> Claim(IEnumerable<string> ids, PendingOp operation)
    {
        lock (_gate)
        {
            var claimed = ids.Where(id => _pending.TryAdd(id, operation)).ToHashSet();
            if (claimed.Count > 0)
            {
                Publish(s => s);
            }

            return claimed;
        }
    }

    private void Release(IEnumerable<string> ids)
    {
        lock (_gate)
        {
            var released = false;
            foreach (var id in ids)
            {
                released |= _pending.Remove(id);
            }

            if (released)
            {
                Publish(s => s);
            }
        }
    }

    /// <summary>Zwraca nazwę usługi, która zakończyła się błędem, więc nie ma na co czekać.</summary>
    private async Task<string?> WaitForDependenciesAsync(ContainerInfo container, string projectName, CancellationToken cancellationToken)
    {
        var conditions = container.DependsOn.Where(d => d.Condition != DependencyCondition.Started).ToList();
        if (conditions.Count == 0)
        {
            return null;
        }

        var ready = await WaitUntilAsync(
            snapshot => conditions.All(d => IsSatisfied(d, Find(snapshot, d))) || FindFailed(snapshot) is not null,
            _options.DependencyTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!ready)
        {
            _logger.LogWarning("Zależności kontenera {Name} nie są gotowe – uruchamiam mimo to.", container.Name);
        }

        return FindFailed(Current);

        IEnumerable<ContainerInfo> Find(StoreSnapshot snapshot, ServiceDependency dependency) =>
            snapshot.Containers.Where(c => c.ComposeProject == projectName && c.ComposeService == dependency.Service);

        string? FindFailed(StoreSnapshot snapshot) => conditions
            .FirstOrDefault(d => Find(snapshot, d).Any(c => c is { State: RunState.Exited, ExitCode: not (null or 0), Pending: PendingOp.None }))?.Service;
    }

    private static bool IsSatisfied(ServiceDependency dependency, IEnumerable<ContainerInfo> containers) => containers.All(c => dependency.Condition switch
    {
        DependencyCondition.Healthy => c.State == RunState.Running && c.Health is HealthState.Healthy or HealthState.None,
        DependencyCondition.CompletedSuccessfully => c is { State: RunState.Exited, ExitCode: 0, Pending: PendingOp.None },
        _ => true,
    });

    private static bool IsCompletedDependency(ContainerInfo container, ComposeProject project) =>
        container is { State: RunState.Exited, ExitCode: 0 }
        && project.Containers.Any(other => other.DependsOn.Any(d =>
            d.Condition == DependencyCondition.CompletedSuccessfully && d.Service == container.ComposeService));

    private ComposeProject? FindProject(string name) =>
        ComposeGrouper.Group(Current.Containers).Projects.FirstOrDefault(p => p.Name == name);

    // ---------- Publikacja ----------

    private void Publish(Func<StoreSnapshot, StoreSnapshot> change)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            var next = change(_current);
            var containers = next.Containers
                .Select(c => _pending.GetValueOrDefault(c.Id) is var pending && pending != c.Pending ? c with { Pending = pending } : c)
                .ToImmutableArray();

            _current = next with
            {
                Containers = containers,
                Aggregate = AggregateStatusCalculator.Calculate(next.Engine, containers, now),
                Updated = now,
            };

            // Jednorazowy budzik tylko wtedy, gdy jest awaria do "wygaszenia" po 10 minutach.
            var expiry = _current.Engine == EngineState.Online ? AggregateStatusCalculator.NextExpiry(containers, now) : null;
            _problemExpiry.Change(expiry is { } at ? at - now + TimeSpan.FromMilliseconds(50) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

            // Wywołanie pod blokadą gwarantuje, że subskrybenci dostaną migawki w kolejności.
            Changed?.Invoke(_current);
        }
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Pętla i tak zaraz się obudzi.
        }
    }

    private sealed class UnsupportedEngineException(UnsupportedReason reason, string? version) : Exception(reason.ToString())
    {
        public UnsupportedReason Reason { get; } = reason;

        public string? Version { get; } = version;
    }
}
