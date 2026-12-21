namespace DockTray.Core.State;

/// <summary>Stan całości – decyduje o wariancie ikony w trayu.</summary>
public enum AggregateStatus
{
    EngineOff,
    Idle,
    Partial,
    Running,
    Problem,
}

public static class AggregateStatusCalculator
{
    /// <summary>Jak długo po awaryjnym zakończeniu kontenera ikona pokazuje problem.</summary>
    public static readonly TimeSpan ProblemWindow = TimeSpan.FromMinutes(10);

    public static AggregateStatus Calculate(EngineState engine, IReadOnlyCollection<ContainerInfo> containers, DateTimeOffset now)
    {
        if (engine != EngineState.Online)
        {
            return AggregateStatus.EngineOff;
        }

        if (containers.Any(c => IsProblem(c, now)))
        {
            return AggregateStatus.Problem;
        }

        if (ComposeGrouper.Group(containers).Projects.Any(p => p.State == GroupState.Partial))
        {
            return AggregateStatus.Partial;
        }

        return containers.Any(c => c.IsActive) ? AggregateStatus.Running : AggregateStatus.Idle;
    }

    public static bool IsProblem(ContainerInfo container, DateTimeOffset now) =>
        (container.State == RunState.Running && container.Health == HealthState.Unhealthy)
        || (container.HasFailed && container.FinishedAt is { } finished && now - finished < ProblemWindow);

    /// <summary>Kiedy najbliższa awaria „przeterminuje się” i trzeba przeliczyć stan. <c>null</c> = nigdy.</summary>
    public static DateTimeOffset? NextExpiry(IEnumerable<ContainerInfo> containers, DateTimeOffset now)
    {
        DateTimeOffset? next = null;
        foreach (var container in containers)
        {
            if (container.HasFailed && container.FinishedAt is { } finished)
            {
                var expiry = finished + ProblemWindow;
                if (expiry > now && (next is null || expiry < next))
                {
                    next = expiry;
                }
            }
        }

        return next;
    }
}
