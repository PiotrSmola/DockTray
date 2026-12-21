using System.Collections.Immutable;
using DockTray.Core.Settings;
using DockTray.Core.State;
using DockTray.Presentation.Localization;

namespace DockTray.Presentation.Flyout;

/// <summary>Układa płaską listę wierszy z migawki stanu, ustawień i wyszukiwanej frazy.</summary>
internal sealed class RowBuilder(IRowActions actions)
{
    // Typowe porty HTTP. Pierwszy pasujący otwiera „Otwórz w przeglądarce”; bazy danych i kolejki celowo pomijamy.
    private static readonly HashSet<int> NonHttpPorts =
        [21, 22, 25, 53, 110, 143, 389, 465, 587, 636, 993, 995, 1433, 1521, 1883, 2181, 3306, 4222, 5432, 5672, 6379, 9042, 9092, 11211, 26257, 27017];

    // Wiersze żyją między odświeżeniami, żeby zmiana jednego kontenera nie przebudowała całej listy.
    private readonly Dictionary<string, RowViewModel> _cache = [];

    public List<RowViewModel> Build(IReadOnlyCollection<ContainerInfo> containers, AppSettings settings, Texts texts, string search, bool live, DateTimeOffset now)
    {
        var visible = containers.Where(c => !settings.Hidden.Contains(c.Key)).ToList();
        var grouped = ComposeGrouper.Group(visible);
        var searching = search.Length > 0;
        var rows = new List<RowViewModel>();

        bool IsShown(ContainerInfo c) =>
            (!live || settings.ShowStopped || c.IsActive || c.Pending != PendingOp.None || settings.Pinned.Contains(c.Key))
            && (!searching || Matches(c, search));

        var pinned = settings.Pinned
            .SelectMany(key => visible.Where(c => c.Key == key))
            .Where(IsShown)
            .ToList();
        if (pinned.Count > 0)
        {
            rows.Add(Section("pinned", texts.Pinned));
            rows.AddRange(pinned.Select(c => Container("pin:" + c.Id, c, DisplayName(c, qualified: true), nested: false, texts, settings, live, now)));
        }

        var projects = new List<RowViewModel>();
        foreach (var project in grouped.Projects)
        {
            var shown = project.Containers.Where(IsShown).ToList();
            if (shown.Count == 0)
            {
                continue;
            }

            // W trakcie wyszukiwania zwinięta grupa ukrywałaby trafienia.
            var expanded = searching || !settings.CollapsedProjects.Contains(project.Name);
            projects.Add(Project(project, expanded, texts, live));
            if (expanded)
            {
                projects.AddRange(shown.Select(c => Container("in:" + c.Id, c, DisplayName(c, project.Containers), nested: true, texts, settings, live, now)));
            }
        }

        if (projects.Count > 0)
        {
            rows.Add(Section("projects", texts.ComposeProjects));
            rows.AddRange(projects);
        }

        var singles = grouped.Singles.Where(c => IsShown(c) && !settings.Pinned.Contains(c.Key)).ToList();
        if (singles.Count > 0)
        {
            rows.Add(Section("singles", texts.SingleContainers));
            rows.AddRange(singles.Select(c => Container("one:" + c.Id, c, c.Name, nested: false, texts, settings, live, now)));
        }

        PruneCache(rows);
        return rows;
    }

    /// <summary>Migawka „ostatnio widzianych” kontenerów, z której da się włączyć kontener przy wyłączonym silniku.</summary>
    public static ImmutableArray<ContainerInfo> FromLastKnown(IEnumerable<KnownContainer> known) =>
    [
        .. known.Select(k => new ContainerInfo
        {
            Id = k.Key,
            Name = k.Name,
            Image = k.Image,
            State = RunState.Exited,
            ComposeProject = k.Project,
            ComposeService = k.Project is null ? null : k.Key[(k.Project.Length + 1)..],
            ComposeWorkingDir = k.WorkingDir,
        }),
    ];

    private static bool Matches(ContainerInfo container, string search) =>
        container.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || container.Image.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || (container.ComposeProject?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false)
        || (container.ComposeService?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false);

    // W projekcie wystarczy nazwa usługi, chyba że działa w kilku kopiach (docker compose up --scale).
    private static string DisplayName(ContainerInfo container, ImmutableArray<ContainerInfo> siblings) =>
        container.ComposeService is { } service && siblings.Count(s => s.ComposeService == service) == 1 ? service : container.Name;

    private static string DisplayName(ContainerInfo container, bool qualified) =>
        qualified && container is { ComposeProject: { } project, ComposeService: { } service } ? $"{project}/{service}" : container.Name;

    private T Row<T>(string key, Func<T> create)
        where T : RowViewModel
    {
        if (_cache.TryGetValue(key, out var existing) && existing is T row)
        {
            return row;
        }

        row = create();
        _cache[key] = row;
        return row;
    }

    private void PruneCache(List<RowViewModel> rows)
    {
        var used = rows.Select(r => r.Key).ToHashSet();
        foreach (var key in _cache.Keys.Where(k => !used.Contains(k)).ToList())
        {
            _cache.Remove(key);
        }
    }

    private SectionRowViewModel Section(string key, string title)
    {
        var row = Row("section:" + key, () => new SectionRowViewModel("section:" + key));
        row.Title = title;
        row.AutomationName = title;
        return row;
    }

    private ProjectRowViewModel Project(ComposeProject project, bool expanded, Texts texts, bool live)
    {
        var row = Row("project:" + project.Name, () => new ProjectRowViewModel(project.Name, actions));
        row.Folder = project.WorkingDir;
        row.CountText = $"{project.RunningCount}/{project.Containers.Length}";
        row.Switch = project.State switch
        {
            GroupState.Running => SwitchState.On,
            GroupState.Partial => SwitchState.Mixed,
            _ => SwitchState.Off,
        };
        row.IsBusy = live && project.Containers.Any(c => c.Pending != PendingOp.None);
        row.IsExpanded = expanded;
        row.ExpandLabel = Texts.Format(expanded ? texts.Collapse : texts.Expand, project.Name);
        row.AutomationName = Texts.Format(texts.ProjectStatus, project.Name, project.RunningCount, project.Containers.Length);
        return row;
    }

    private ContainerRowViewModel Container(
        string key, ContainerInfo container, string name, bool nested, Texts texts, AppSettings settings, bool live, DateTimeOffset now)
    {
        var row = Row(key, () => new ContainerRowViewModel(key, actions));
        var state = StateText(container, texts, now);

        row.Container = live ? container : null;
        row.ContainerKey = container.Key;
        row.Name = name;
        row.IsNested = nested;
        row.Subtitle = live ? $"{container.Image} · {state}" : container.Image;
        row.Dot = live ? Dot(container) : DotKind.Off;
        row.IsError = live && row.Dot == DotKind.Error;
        row.IsLive = live;
        row.IsOn = container.Pending switch
        {
            PendingOp.Starting or PendingOp.Restarting => true,
            PendingOp.Stopping => false,
            _ => container.IsActive,
        };
        row.IsBusy = container.Pending != PendingOp.None;
        row.PortText = container.Ports.FirstOrDefault(p => p.HostPort is not null) is { } port ? $"{port.HostPort}→{port.ContainerPort}" : "";
        row.BrowserUrl = live && container.State == RunState.Running ? BrowserUrl(container) : null;
        row.Folder = container.ComposeWorkingDir;
        row.IsPinned = settings.Pinned.Contains(container.Key);
        row.PinLabel = row.IsPinned ? texts.Unpin : texts.Pin;
        row.AutomationName = container switch
        {
            { Pending: not PendingOp.None } => Texts.Format(texts.ContainerBusy, name, state),
            { IsActive: false, HasFailed: false } => Texts.Format(texts.ContainerOff, name),
            { State: RunState.Running, Health: not HealthState.Unhealthy } => Texts.Format(texts.ContainerOn, name),
            _ => Texts.Format(texts.ContainerBusy, name, state),
        };
        return row;
    }

    private static string? BrowserUrl(ContainerInfo container)
    {
        var port = container.Ports.FirstOrDefault(p => p is { HostPort: not null, Protocol: "tcp" } && !NonHttpPorts.Contains(p.ContainerPort));
        return port is null ? null : (port.ContainerPort is 443 or 8443 ? "https" : "http") + $"://localhost:{port.HostPort}";
    }

    private static DotKind Dot(ContainerInfo container) => container switch
    {
        { Pending: not PendingOp.None } => DotKind.Warning,
        { HasFailed: true } => DotKind.Error,
        { State: RunState.Running, Health: HealthState.Unhealthy } => DotKind.Error,
        { State: RunState.Running } => DotKind.Running,
        { State: RunState.Paused or RunState.Restarting } => DotKind.Warning,
        _ => DotKind.Off,
    };

    private static string StateText(ContainerInfo container, Texts texts, DateTimeOffset now) => container switch
    {
        { Pending: PendingOp.Starting } => texts.StateStarting,
        { Pending: PendingOp.Stopping } => texts.StateStopping,
        { Pending: PendingOp.Restarting } => texts.StateRestarting,
        { State: RunState.Dead } => texts.StateDead,
        { HasFailed: true } => Texts.Format(texts.StateFailed, container.ExitCode),
        { State: RunState.Running, Health: HealthState.Unhealthy } => texts.StateUnhealthy,
        { State: RunState.Paused } => texts.StatePaused,
        { State: RunState.Restarting } => texts.StateCrashLoop,
        { State: RunState.Created } => texts.StateCreated,
        { State: RunState.Running } => texts.Grammar.UpFor(Elapsed(container.StartedAt, now)),
        { FinishedAt: null } => texts.StateStopped,
        _ => texts.Grammar.StoppedAgo(Elapsed(container.FinishedAt, now)),
    };

    // Zegar silnika potrafi wyprzedzać nasz o ułamek sekundy.
    private static TimeSpan Elapsed(DateTimeOffset? since, DateTimeOffset now) =>
        since is { } start && now > start ? now - start : TimeSpan.Zero;
}
