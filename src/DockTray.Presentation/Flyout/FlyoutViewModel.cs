using System.Collections.Immutable;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DockTray.Core.Engine;
using DockTray.Core.Settings;
using DockTray.Core.State;
using DockTray.Presentation.Localization;
using DockTray.Presentation.Platform;
using DockTray.Presentation.Settings;
using DockTray.Presentation.Updates;

namespace DockTray.Presentation.Flyout;

/// <summary>
/// Stan flyoutu i ikony w trayu. Wszystkie publiczne metody i właściwości są używane tylko na wątku interfejsu;
/// zmiany z innych wątków trafiają tu przez <see cref="IPlatformServices.Post"/>.
/// </summary>
public sealed partial class FlyoutViewModel : ObservableObject, IRowActions, IDisposable
{
    /// <summary>Od ilu kontenerów wyszukiwarka jest widoczna.</summary>
    public const int SearchThreshold = 8;

    private const string InstallUrl = "https://docs.docker.com/get-started/get-docker/";

    private readonly ContainerStore _store;
    private readonly EngineController _engine;
    private readonly SettingsStore _settings;
    private readonly UpdateCoordinator _updates;
    private readonly IPlatformServices _platform;
    private readonly TimeProvider _time;
    private readonly bool _customEndpoint;
    private readonly RowBuilder _rowBuilder;
    private readonly ITimer _startingClock;
    private int _refreshQueued;
    private bool _showLastKnown;
    private bool _isTicking;

    public FlyoutViewModel(
        ContainerStore store,
        EngineController engine,
        SettingsStore settings,
        UpdateCoordinator updates,
        IPlatformServices platform,
        bool customEndpoint,
        TimeProvider? timeProvider = null)
    {
        _store = store;
        _engine = engine;
        _settings = settings;
        _updates = updates;
        _platform = platform;
        _time = timeProvider ?? TimeProvider.System;
        _customEndpoint = customEndpoint;
        _rowBuilder = new RowBuilder(this);
        _startingClock = _time.CreateTimer(_ => platform.Post(UpdateStartingElapsed), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        T = Texts.For(settings.Current.Language);
        Settings = new SettingsViewModel(settings, updates, platform);

        store.Changed += _ => QueueRefresh();
        store.Crashed += OnCrashed;
        engine.Changed += QueueRefresh;
        engine.QueuedActionFailed += failures => _platform.Post(() => ReportFailures(failures, T.StartFailed));
        settings.Changed += _ => QueueRefresh();
        updates.Changed += QueueRefresh;

        Refresh();
    }

    /// <summary>Zmienił się stan, tooltip albo menu ikony.</summary>
    public event Action? TrayChanged;

    /// <summary>Interfejs ma przenieść fokus do pola wyszukiwania.</summary>
    public event Action? SearchFocusRequested;

    public SettingsViewModel Settings { get; }

    public ObservableCollection<RowViewModel> Rows { get; } = [];

    public ObservableCollection<QueuedActionViewModel> Queue { get; } = [];

    [ObservableProperty]
    public partial Texts T { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListPage), nameof(IsMessagePage), nameof(IsStartingPage))]
    public partial FlyoutPage Page { get; private set; }

    [ObservableProperty]
    public partial MessagePage? Message { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial DotKind StatusDot { get; private set; }

    /// <summary>Logo w nagłówku: kolorowe, gdy silnik działa albo startuje.</summary>
    [ObservableProperty]
    public partial bool IsEngineActive { get; private set; }

    [ObservableProperty]
    public partial bool IsSearchVisible { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasNoResults { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlert))]
    public partial FlyoutAlert? Alert { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfirmation))]
    public partial Confirmation? Confirmation { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMainVisible))]
    public partial bool IsSettingsOpen { get; private set; }

    [ObservableProperty]
    public partial string StartingElapsed { get; private set; } = "0:00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastKnownText))]
    public partial string LastKnownText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate))]
    public partial string UpdateText { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanOpenDockerDesktop { get; private set; }

    public bool IsListPage => Page == FlyoutPage.List;

    public bool IsMessagePage => Page == FlyoutPage.Message;

    public bool IsStartingPage => Page == FlyoutPage.Starting;

    public bool IsMainVisible => !IsSettingsOpen;

    public bool HasAlert => Alert is not null;

    public bool HasConfirmation => Confirmation is not null;

    public bool HasUpdate => UpdateText.Length > 0;

    /// <summary>Stopka pokazuje „Ostatnio: …” zamiast linku do Docker Desktop.</summary>
    public bool HasLastKnownText => LastKnownText.Length > 0;

    public AggregateStatus TrayStatus { get; private set; }

    public string TrayTooltip { get; private set; } = "";

    public bool IsOpen { get; private set; }

    /// <summary>Pozycje menu „…” we flyoucie i menu ikony (tam z dodatkowymi pozycjami wokół).</summary>
    public IReadOnlyList<TrayMenuItem> EngineMenu { get; private set; } = [];

    public IReadOnlyList<TrayMenuItem> TrayMenu
    {
        get
        {
            var hotkey = _platform.SupportsGlobalHotkey ? _settings.Current.Hotkey : "";
            return
            [
                new TrayMenuItem(TrayCommand.Open, T.OpenDockTray, hotkey, IsDefault: true),
                new TrayMenuItem(TrayCommand.Separator),
                .. EngineMenu,
                .. EngineMenu.Count > 0 ? (TrayMenuItem[])[new TrayMenuItem(TrayCommand.Separator)] : [],
                new TrayMenuItem(TrayCommand.Settings, T.Settings),
                new TrayMenuItem(TrayCommand.Exit, T.Quit),
            ];
        }
    }

    public void OnOpened()
    {
        IsOpen = true;

        // Ukryty flyout nie przebudowuje listy, a „działa od 5 min” i tak trzeba policzyć od nowa.
        Refresh();
    }

    public void OnClosed()
    {
        IsOpen = false;
        _showLastKnown = false;
        SearchText = "";
        Alert = null;
        Confirmation = null;
        IsSettingsOpen = false;
        Settings.OnClosed();
        UpdateStartingClock();
    }

    public void Execute(TrayCommand command)
    {
        switch (command)
        {
            case TrayCommand.Open:
                _platform.ShowFlyout();
                break;
            case TrayCommand.StartEngine:
                StartEngine();
                break;
            case TrayCommand.StopEngine:
                RequestStop(releaseMemory: false);
                break;
            case TrayCommand.ReleaseMemory:
                RequestStop(releaseMemory: true);
                break;
            case TrayCommand.OpenDockerDesktop:
                OpenDockerDesktop();
                break;
            case TrayCommand.Settings:
                _platform.ShowFlyout();
                OpenSettings();
                break;
            case TrayCommand.Exit:
                _platform.Exit();
                break;
        }
    }

    /// <summary>Esc cofa po jednym kroku, a na końcu zamyka flyout.</summary>
    public void HandleEscape()
    {
        if (Confirmation is not null)
        {
            Confirmation = null;
        }
        else if (Settings.IsCapturingHotkey)
        {
            Settings.CancelHotkeyCapture();
        }
        else if (IsSettingsOpen)
        {
            CloseSettings();
        }
        else if (SearchText.Length > 0)
        {
            SearchText = "";
        }
        else
        {
            _platform.HideFlyout();
        }
    }

    public void FocusSearch()
    {
        if (!IsSettingsOpen && Page == FlyoutPage.List)
        {
            // Ctrl+F działa także poniżej progu – wtedy pole pojawia się na żądanie.
            IsSearchVisible = true;
            SearchFocusRequested?.Invoke();
        }
    }

    public void Dispose() => _startingClock.Dispose();

    // ---------- Polecenia ----------

    [RelayCommand]
    private void OpenSettings()
    {
        Confirmation = null;
        IsSettingsOpen = true;
        Settings.Refresh();
    }

    [RelayCommand]
    private void CloseSettings()
    {
        IsSettingsOpen = false;
        Settings.OnClosed();
    }

    [RelayCommand]
    private void DismissAlert() => Alert = null;

    [RelayCommand]
    private void OpenDockerDesktop()
    {
        if (_engine.Platform.OpenDockerDesktop())
        {
            _platform.HideFlyout();
        }
    }

    [RelayCommand]
    private void ToggleLastKnown()
    {
        _showLastKnown = !_showLastKnown;
        Refresh();
    }

    [RelayCommand]
    private void ApplyUpdate()
    {
        // Zwykłe zamknięcie zamiast przerwania procesu: ikona znika z zasobnika od razu.
        _updates.ApplyWhenClosed();
        _platform.Exit();
    }

    [RelayCommand]
    private void OpenInstallPage() => _platform.OpenUrl(InstallUrl);

    [RelayCommand]
    private void StartEngine() => Observe(_engine.StartAsync());

    // ---------- Akcje wierszy ----------

    void IRowActions.ToggleContainer(ContainerRowViewModel row)
    {
        if (row.IsBusy)
        {
            return;
        }

        if (row.Container is not { } container)
        {
            Enqueue(new QueuedAction(false, row.ContainerKey, row.Name, row.Subtitle));
        }
        else if (container.IsActive)
        {
            Observe(_store.StopContainerAsync(container.Id), T.StopFailed);
        }
        else
        {
            Observe(_store.StartContainerAsync(container.Id), T.StartFailed);
        }
    }

    void IRowActions.ToggleProject(ProjectRowViewModel row)
    {
        if (row.IsBusy)
        {
            return;
        }

        if (_store.Current.Engine != EngineState.Online)
        {
            var services = _settings.Current.LastKnown.Where(k => k.Project == row.Name).Select(k => k.Key[(row.Name.Length + 1)..]);
            Enqueue(new QueuedAction(true, row.Name, row.Name, string.Join(", ", services)));
        }
        else if (row.Switch == SwitchState.On)
        {
            Observe(_store.StopProjectAsync(row.Name), T.StopFailed);
        }
        else
        {
            Observe(_store.StartProjectAsync(row.Name), T.StartFailed);
        }
    }

    void IRowActions.ToggleExpanded(string projectName) => _settings.Update(s => s with
    {
        CollapsedProjects = s.CollapsedProjects.Contains(projectName)
            ? [.. s.CollapsedProjects.Where(p => p != projectName)]
            : [.. s.CollapsedProjects, projectName],
    });

    void IRowActions.Restart(ContainerRowViewModel row)
    {
        if (!row.IsBusy && row.Container is { } container)
        {
            Observe(_store.RestartContainerAsync(container.Id), T.RestartFailed);
        }
    }

    void IRowActions.ShowLogs(ContainerRowViewModel row)
    {
        if (row.Container is { } container)
        {
            _platform.HideFlyout();
            _platform.ShowLogs(container.Name);
        }
    }

    void IRowActions.TogglePin(ContainerRowViewModel row) => _settings.Update(s => s with
    {
        Pinned = s.Pinned.Contains(row.ContainerKey)
            ? [.. s.Pinned.Where(k => k != row.ContainerKey)]
            : [.. s.Pinned, row.ContainerKey],
    });

    void IRowActions.Hide(ContainerRowViewModel row) => _settings.Update(s => s with
    {
        Hidden = [.. s.Hidden.Where(k => k != row.ContainerKey), row.ContainerKey],
        Pinned = [.. s.Pinned.Where(k => k != row.ContainerKey)],
    });

    void IRowActions.OpenUrl(string? url)
    {
        if (url is not null)
        {
            _platform.HideFlyout();
            _platform.OpenUrl(url);
        }
    }

    void IRowActions.OpenFolder(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        // Projekt uruchomiony z WSL albo z innego komputera ma ścieżkę, której tu nie ma.
        if (!Directory.Exists(path))
        {
            ShowAlert(T.FolderMissing, path);
            return;
        }

        _platform.HideFlyout();
        _platform.OpenFolder(path);
    }

    void IRowActions.Copy(string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _platform.CopyText(text);
        }
    }

    // ---------- Silnik ----------

    private void Enqueue(QueuedAction action)
    {
        _showLastKnown = false;
        Observe(_engine.EnqueueAsync(action));
    }

    private void RequestStop(bool releaseMemory)
    {
        var running = VisibleOrHidden(_store.Current).Count(c => c.IsActive);
        if (!releaseMemory && running == 0)
        {
            StopEngine(releaseMemory);
            return;
        }

        var text = releaseMemory ? T.ConfirmReleaseText : "";
        if (running > 0)
        {
            text = releaseMemory ? $"{T.Grammar.ConfirmStop(running)}\n\n{text}" : T.Grammar.ConfirmStop(running);
        }

        // Pytanie musi być widoczne także wtedy, gdy polecenie przyszło z menu ikony.
        _platform.ShowFlyout();
        IsSettingsOpen = false;
        Confirmation = new Confirmation(
            releaseMemory ? T.ConfirmReleaseTitle : T.ConfirmStopTitle,
            text,
            releaseMemory ? T.ReleaseMemory : T.StopDocker,
            T.Cancel,
            new RelayCommand(() =>
            {
                Confirmation = null;
                StopEngine(releaseMemory);
            }),
            new RelayCommand(() => Confirmation = null));

        static ImmutableArray<ContainerInfo> VisibleOrHidden(StoreSnapshot snapshot) =>
            snapshot.Engine == EngineState.Online ? snapshot.Containers : [];
    }

    private async void StopEngine(bool releaseMemory)
    {
        if (await _engine.StopAsync(releaseMemory).ConfigureAwait(false) != EngineResult.Ok)
        {
            _platform.Post(() => ShowAlert(T.EngineStopFailed, T.EngineStartFailedText));
        }
    }

    private async void Observe(Task<EngineResult> start)
    {
        var result = await start.ConfigureAwait(false);
        if (result == EngineResult.Ok)
        {
            return;
        }

        _platform.Post(() => ShowAlert(result == EngineResult.TimedOut ? T.EngineStartTimedOut : T.EngineStartFailed, T.EngineStartFailedText));
    }

    private async void Observe(Task<IReadOnlyList<OperationFailure>> operation, string titleTemplate)
    {
        var failures = await operation.ConfigureAwait(false);
        if (failures.Count > 0)
        {
            _platform.Post(() => ReportFailures(failures, titleTemplate));
        }
    }

    private void ReportFailures(IReadOnlyList<OperationFailure> failures, string titleTemplate)
    {
        var names = failures.Select(f => _store.Current.Containers.FirstOrDefault(c => c.Name == f.ContainerName)?.ComposeService ?? f.ContainerName);
        ShowAlert(
            Texts.Format(titleTemplate, string.Join(", ", names)),
            string.Join('\n', failures.Select(f => DockerErrorText.Humanize(f.Message, T)).Distinct()));
    }

    /// <summary>Błąd przy zamkniętym flyoucie idzie jako powiadomienie, bo pasek nad listą nikt by nie zobaczył.</summary>
    private void ShowAlert(string title, string text)
    {
        if (IsOpen)
        {
            Alert = new FlyoutAlert(title, text);
        }
        else
        {
            _platform.Notify(title, text);
        }
    }

    private void OnCrashed(ContainerCrash crash)
    {
        if (!_settings.Current.NotifyOnCrash)
        {
            return;
        }

        var hidden = _store.Current.Containers.Any(c => c.Name == crash.Name && _settings.Current.Hidden.Contains(c.Key));
        if (!hidden)
        {
            _platform.Post(() => _platform.Notify(Texts.Format(T.CrashTitle, crash.Name), Texts.Format(T.CrashText, crash.ExitCode)));
        }
    }

    // ---------- Odświeżanie ----------

    partial void OnSearchTextChanged(string value) => RefreshRows();

    private void QueueRefresh()
    {
        // Seria zmian migawki = jedno odświeżenie interfejsu.
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 0)
        {
            _platform.Post(() =>
            {
                Volatile.Write(ref _refreshQueued, 0);
                Refresh();
            });
        }
    }

    private void Refresh()
    {
        var settings = _settings.Current;
        var snapshot = _store.Current;

        if (Texts.For(settings.Language) is var texts && texts != T)
        {
            T = texts;
        }

        RememberContainers(snapshot, settings);
        RefreshHeader(snapshot, settings);
        RefreshPage(snapshot, settings);
        RefreshRows();
        RefreshQueue();
        UpdateStartingClock();
        UpdateText = _updates.State == UpdateState.Ready ? Texts.Format(T.UpdateReady, _updates.ReadyVersion) : "";
        Settings.Refresh();
    }

    private void RefreshHeader(StoreSnapshot snapshot, AppSettings settings)
    {
        var visible = snapshot.Containers.Where(c => !settings.Hidden.Contains(c.Key)).ToList();
        var running = visible.Count(c => c.IsActive);
        var operation = _engine.Operation;
        var now = _time.GetUtcNow();

        (StatusText, StatusDot) = (snapshot.Engine, operation) switch
        {
            (EngineState.Online or EngineState.Offline, EngineOperation.Stopping) => (T.EngineStopping, DotKind.Warning),
            (EngineState.Online, _) => (T.Grammar.EngineRunning(running, visible.Count), DotKind.Running),
            (EngineState.Starting, _) => (T.EngineStarting, DotKind.Warning),
            (EngineState.AccessDenied, _) => (T.EngineAccessDenied, DotKind.Error),
            (EngineState.Unsupported, _) => (T.EngineUnsupported, DotKind.Error),
            (EngineState.Unknown, _) => (T.EngineConnecting, DotKind.Hollow),
            _ => (T.EngineOff, DotKind.Hollow),
        };
        IsEngineActive = snapshot.Engine is EngineState.Online or EngineState.Starting;
        CanOpenDockerDesktop = _engine.Platform.HasDockerDesktop;

        var status = AggregateStatusCalculator.Calculate(snapshot.Engine, visible, now);
        var problems = visible.Count(c => AggregateStatusCalculator.IsProblem(c, now));
        var tooltip = snapshot.Engine switch
        {
            EngineState.Online => T.Grammar.TrayRunning(running, visible.Count, problems),
            EngineState.Starting => T.TrayStarting,
            EngineState.Offline when _engine.Platform.CanControlEngine => T.TrayOffHint,
            EngineState.Unknown => "DockTray",
            _ => T.TrayOff,
        };

        var menu = BuildEngineMenu(snapshot.Engine, operation);
        if (status != TrayStatus || tooltip != TrayTooltip || !menu.SequenceEqual(EngineMenu))
        {
            TrayStatus = status;
            TrayTooltip = tooltip;
            EngineMenu = menu;
            OnPropertyChanged(nameof(EngineMenu));
            TrayChanged?.Invoke();
        }
    }

    private List<TrayMenuItem> BuildEngineMenu(EngineState engine, EngineOperation operation)
    {
        var platform = _engine.Platform;
        var idle = operation == EngineOperation.None && engine != EngineState.Starting;
        var menu = new List<TrayMenuItem>();

        if (platform.CanControlEngine)
        {
            menu.Add(engine == EngineState.Online
                ? new TrayMenuItem(TrayCommand.StopEngine, T.StopDocker, IsEnabled: idle)
                : new TrayMenuItem(TrayCommand.StartEngine, T.StartDocker, IsEnabled: idle));
        }

        if (platform.CanReleaseMemory)
        {
            menu.Add(new TrayMenuItem(TrayCommand.ReleaseMemory, T.ReleaseMemory, "wsl --shutdown", IsEnabled: idle));
        }

        if (platform.HasDockerDesktop)
        {
            menu.Add(new TrayMenuItem(TrayCommand.OpenDockerDesktop, T.OpenDockerDesktop));
        }

        return menu;
    }

    private void RefreshPage(StoreSnapshot snapshot, AppSettings settings)
    {
        var known = settings.LastKnown.Where(k => !settings.Hidden.Contains(k.Key)).ToList();
        var offline = snapshot.Engine is EngineState.Offline or EngineState.Unknown;
        var canQueue = offline && _engine.Platform.CanControlEngine && known.Count > 0;
        LastKnownText = canQueue
            ? T.Grammar.LastKnown(known.Count, known.Select(k => k.Project).OfType<string>().Distinct().Count())
            : "";

        if (snapshot.Engine == EngineState.Starting)
        {
            Page = FlyoutPage.Starting;
            Message = null;
            return;
        }

        if (snapshot.Engine == EngineState.Online && snapshot.Containers.Length > 0)
        {
            var anyVisible = snapshot.Containers.Any(c =>
                !settings.Hidden.Contains(c.Key) && (settings.ShowStopped || c.IsActive || c.Pending != PendingOp.None || settings.Pinned.Contains(c.Key)));
            Message = anyVisible ? null : new MessagePage(T.EmptyTitle, T.AllHiddenText);
        }
        else
        {
            Message = _showLastKnown && canQueue ? null : CreateMessage(snapshot);
        }

        Page = Message is null ? FlyoutPage.List : FlyoutPage.Message;
    }

    private MessagePage CreateMessage(StoreSnapshot snapshot)
    {
        var platform = _engine.Platform;
        return snapshot switch
        {
            { Engine: EngineState.Online } => new MessagePage(T.EmptyTitle, T.EmptyText),
            { Engine: EngineState.AccessDenied } => new MessagePage(
                T.AccessDeniedTitle, OperatingSystem.IsWindows() ? T.AccessDeniedTextWindows : T.AccessDeniedTextUnix),
            { UnsupportedReason: UnsupportedReason.WindowsContainers } => new MessagePage(
                T.WindowsContainersTitle, T.WindowsContainersText, LinkLabel: DesktopLink(), LinkCommand: OpenDockerDesktopCommand),
            { UnsupportedReason: UnsupportedReason.ApiTooOld } => new MessagePage(
                T.ApiTooOldTitle, Texts.Format(T.ApiTooOldText, snapshot.Version), LinkLabel: DesktopLink(), LinkCommand: OpenDockerDesktopCommand),
            { UnsupportedReason: UnsupportedReason.RemoteHost } => new MessagePage(T.RemoteHostTitle, T.RemoteHostText),
            _ when platform.CanControlEngine => new MessagePage(
                T.EngineOffTitle,
                platform.HasDockerDesktop ? T.EngineOffText : T.EngineOffTextNoDesktop,
                T.StartDocker,
                StartEngineCommand,
                DesktopLink(),
                OpenDockerDesktopCommand),
            _ when _customEndpoint => new MessagePage(T.EngineOffTitle, T.EngineOffTextManual),
            _ => new MessagePage(T.NotInstalledTitle, T.NotInstalledText, T.NotInstalledButton, OpenInstallPageCommand),
        };

        string? DesktopLink() => platform.HasDockerDesktop ? T.OpenDockerDesktop : null;
    }

    private void RefreshRows()
    {
        // Przy zamkniętym flyoucie nikt nie patrzy; lista powstanie przy otwarciu.
        if (!IsOpen)
        {
            return;
        }

        var snapshot = _store.Current;
        var settings = _settings.Current;
        var live = snapshot.Engine == EngineState.Online;
        IReadOnlyCollection<ContainerInfo> containers = Page != FlyoutPage.List ? []
            : live ? snapshot.Containers
            : RowBuilder.FromLastKnown(settings.LastKnown);

        var total = containers.Count(c => !settings.Hidden.Contains(c.Key));
        IsSearchVisible = Page == FlyoutPage.List && (total > SearchThreshold || SearchText.Length > 0 || (IsSearchVisible && total > 0));

        var rows = _rowBuilder.Build(containers, settings, T, SearchText.Trim(), live, _time.GetUtcNow());
        RowListUpdater.Apply(Rows, rows);
        HasNoResults = Page == FlyoutPage.List && rows.Count == 0 && SearchText.Length > 0;
    }

    private void RefreshQueue()
    {
        var desired = _engine.Queue.Select(q =>
        {
            var title = Texts.Format(q.IsProject ? T.QueuedProject : T.QueuedContainer, q.DisplayName);
            return (Action: q, Title: title);
        }).ToList();

        if (desired.Select(d => d.Title).SequenceEqual(Queue.Select(q => q.Title)))
        {
            return;
        }

        Queue.Clear();
        foreach (var (action, title) in desired)
        {
            Queue.Add(new QueuedActionViewModel(title, action.Details, Texts.Format(T.CancelQueued, title), new RelayCommand(() => _engine.Cancel(action))));
        }

        OnPropertyChanged(nameof(HasQueue));
    }

    public bool HasQueue => Queue.Count > 0;

    // Sekundnik działa tylko wtedy, gdy ktoś patrzy na ekran uruchamiania.
    private void UpdateStartingClock()
    {
        var shouldTick = IsOpen && _engine.StartRequestedAt is not null;
        if (shouldTick != _isTicking)
        {
            _isTicking = shouldTick;
            var period = shouldTick ? TimeSpan.FromSeconds(1) : Timeout.InfiniteTimeSpan;
            _startingClock.Change(period, period);
        }

        UpdateStartingElapsed();
    }

    private void UpdateStartingElapsed()
    {
        if (_engine.StartRequestedAt is { } since)
        {
            var elapsed = _time.GetUtcNow() - since;
            StartingElapsed = $"{(int)elapsed.TotalMinutes}:{Math.Max(0, elapsed.Seconds):00}";
        }
        else
        {
            StartingElapsed = "";
        }
    }

    private void RememberContainers(StoreSnapshot snapshot, AppSettings settings)
    {
        if (snapshot.Engine != EngineState.Online)
        {
            return;
        }

        var known = snapshot.Containers
            .Select(c => new KnownContainer(c.Key, c.Name, c.Image, c.ComposeProject, c.ComposeWorkingDir))
            .DistinctBy(k => k.Key)
            .OrderBy(k => k.Key, StringComparer.Ordinal)
            .ToList();

        if (!known.SequenceEqual(settings.LastKnown))
        {
            _settings.Update(s => s with { LastKnown = known });
        }
    }
}
