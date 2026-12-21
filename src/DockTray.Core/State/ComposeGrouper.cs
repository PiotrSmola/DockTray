using System.Collections.Immutable;

namespace DockTray.Core.State;

public enum GroupState
{
    Stopped,
    Partial,
    Running,
}

/// <param name="RunningCount">Ile kontenerów działa (razem z jednorazowymi, które skończyły pracę zgodnie z planem).</param>
public sealed record ComposeProject(
    string Name,
    string? WorkingDir,
    ImmutableArray<ContainerInfo> Containers,
    GroupState State,
    int RunningCount);

public sealed record GroupedContainers(ImmutableArray<ComposeProject> Projects, ImmutableArray<ContainerInfo> Singles);

public static class ComposeGrouper
{
    public static GroupedContainers Group(IEnumerable<ContainerInfo> containers)
    {
        var singles = ImmutableArray.CreateBuilder<ContainerInfo>();
        var projects = new SortedDictionary<string, List<ContainerInfo>>(StringComparer.OrdinalIgnoreCase);

        foreach (var container in containers)
        {
            if (container.ComposeProject is { Length: > 0 } project)
            {
                if (!projects.TryGetValue(project, out var list))
                {
                    projects[project] = list = [];
                }

                list.Add(container);
            }
            else
            {
                singles.Add(container);
            }
        }

        return new GroupedContainers(
            [.. projects.Select(p => CreateProject(p.Key, p.Value))],
            [.. singles.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)]);
    }

    private static ComposeProject CreateProject(string name, List<ContainerInfo> containers)
    {
        // Usługa typu "migrate", na którą inne czekają przez service_completed_successfully,
        // po poprawnym zakończeniu nie może wiecznie oznaczać projektu jako częściowo działającego.
        var jobs = containers
            .SelectMany(c => c.DependsOn)
            .Where(d => d.Condition == DependencyCondition.CompletedSuccessfully)
            .Select(d => d.Service)
            .ToHashSet(StringComparer.Ordinal);

        bool IsFinishedJob(ContainerInfo c) =>
            c is { State: RunState.Exited, ExitCode: 0, ComposeService: { } service } && jobs.Contains(service);

        var active = containers.Count(c => c.IsActive);
        var satisfied = active == 0 ? 0 : active + containers.Count(IsFinishedJob);

        var state = active == 0 ? GroupState.Stopped
            : satisfied == containers.Count ? GroupState.Running
            : GroupState.Partial;

        return new ComposeProject(
            name,
            containers.Select(c => c.ComposeWorkingDir).FirstOrDefault(d => !string.IsNullOrEmpty(d)),
            [.. containers.OrderBy(c => c.ComposeService ?? c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)],
            state,
            satisfied);
    }

    /// <summary>
    /// Dzieli kontenery na fale startu według <c>depends_on</c>. Kontenery z jednej fali startują równolegle.
    /// Cykl zależności = start wszystkich naraz, bez kolejności.
    /// </summary>
    public static ImmutableArray<ImmutableArray<ContainerInfo>> StartOrder(IReadOnlyCollection<ContainerInfo> containers)
    {
        var services = containers.Select(ServiceName).ToHashSet(StringComparer.Ordinal);
        var remaining = containers.ToList();
        var started = new HashSet<string>(StringComparer.Ordinal);
        var waves = ImmutableArray.CreateBuilder<ImmutableArray<ContainerInfo>>();

        while (remaining.Count > 0)
        {
            var wave = remaining
                .Where(c => c.DependsOn.All(d => !services.Contains(d.Service) || started.Contains(d.Service)))
                .ToImmutableArray();

            if (wave.IsEmpty)
            {
                return [[.. containers]];
            }

            waves.Add(wave);
            remaining.RemoveAll(wave.Contains);
            started.UnionWith(wave.Select(ServiceName));
        }

        return waves.ToImmutable();
    }

    private static string ServiceName(ContainerInfo container) => container.ComposeService ?? container.Name;
}
