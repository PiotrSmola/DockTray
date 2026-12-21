using System.Collections.Immutable;

namespace DockTray.Core.State;

public enum EngineState
{
    Unknown,
    Offline,
    Starting,
    Online,
    AccessDenied,
    Unsupported,
}

/// <summary>Dlaczego silnik jest w stanie <see cref="EngineState.Unsupported"/>.</summary>
public enum UnsupportedReason
{
    None,
    WindowsContainers,
    ApiTooOld,
    RemoteHost,
}

public enum RunState
{
    Running,
    Paused,
    Restarting,
    Exited,
    Created,
    Dead,
}

public enum PendingOp
{
    None,
    Starting,
    Stopping,
    Restarting,
}

public enum HealthState
{
    None,
    Starting,
    Healthy,
    Unhealthy,
}

public enum DependencyCondition
{
    Started,
    Healthy,
    CompletedSuccessfully,
}

public sealed record PortBinding(int? HostPort, int ContainerPort, string Protocol);

public sealed record ServiceDependency(string Service, DependencyCondition Condition);

public sealed record ContainerInfo
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Image { get; init; }

    public required RunState State { get; init; }

    public HealthState Health { get; init; }

    /// <summary>Kod wyjścia; istotny tylko dla zakończonych kontenerów.</summary>
    public int? ExitCode { get; init; }

    public DateTimeOffset? StartedAt { get; init; }

    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>Zatrzymany celowo (stop/kill), więc niezerowy kod wyjścia nie jest awarią.</summary>
    public bool StoppedOnPurpose { get; init; }

    public ImmutableArray<PortBinding> Ports { get; init; } = [];

    public string? ComposeProject { get; init; }

    public string? ComposeService { get; init; }

    public string? ComposeWorkingDir { get; init; }

    public ImmutableArray<ServiceDependency> DependsOn { get; init; } = [];

    public PendingOp Pending { get; init; }

    /// <summary>Kontener zajmuje zasoby: działa, jest wstrzymany albo właśnie się restartuje.</summary>
    public bool IsActive => State is RunState.Running or RunState.Paused or RunState.Restarting;

    public bool HasFailed => State is RunState.Dead
        || (State is RunState.Exited && ExitCode is not (null or 0) && !StoppedOnPurpose);

    /// <summary>
    /// Klucz przypięcia i ukrycia. ID zmienia się po <c>docker compose up --force-recreate</c>,
    /// a projekt/usługa i nazwa zostają.
    /// </summary>
    public string Key => ComposeProject is null ? Name : $"{ComposeProject}/{ComposeService ?? Name}";
}

public sealed record StoreSnapshot(
    EngineState Engine,
    ImmutableArray<ContainerInfo> Containers,
    AggregateStatus Aggregate,
    DateTimeOffset Updated)
{
    public UnsupportedReason UnsupportedReason { get; init; }

    /// <summary>Wersja silnika albo – dla <see cref="UnsupportedReason.ApiTooOld"/> – wersja API.</summary>
    public string? Version { get; init; }

    public static StoreSnapshot Empty { get; } =
        new(EngineState.Unknown, [], AggregateStatus.EngineOff, DateTimeOffset.MinValue);
}
