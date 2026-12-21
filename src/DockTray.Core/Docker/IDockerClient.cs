namespace DockTray.Core.Docker;

/// <summary>Zdarzenie kontenera ze strumienia <c>/events</c>.</summary>
/// <param name="ContainerId">Pełne ID kontenera.</param>
/// <param name="Action">Nazwa zdarzenia bez dopisków, np. <c>health_status</c> zamiast <c>health_status: healthy</c>.</param>
public sealed record DockerEvent(string ContainerId, string Action, string? ContainerName, int? ExitCode, int? Signal);

/// <param name="ServerTime">Zegar silnika – punkt startowy dla <c>/events?since=</c>, odporny na rozjazd zegara WSL.</param>
public sealed record PingResult(DateTimeOffset ServerTime);

public interface IDockerClient
{
    Task<PingResult> PingAsync(CancellationToken cancellationToken);

    /// <summary>Pobiera wersję i ustala prefiks <c>/v{ApiVersion}/</c> dla kolejnych żądań.</summary>
    Task<VersionResponse> GetVersionAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ContainerSummaryResponse>> ListContainersAsync(CancellationToken cancellationToken);

    Task<ContainerInspectResponse> InspectContainerAsync(string id, CancellationToken cancellationToken);

    Task StartContainerAsync(string id, CancellationToken cancellationToken);

    Task StopContainerAsync(string id, int timeoutSeconds, CancellationToken cancellationToken);

    Task RestartContainerAsync(string id, int timeoutSeconds, CancellationToken cancellationToken);

    /// <summary>
    /// Otwiera strumień zdarzeń kontenerów. Zadanie kończy się dopiero, gdy silnik potwierdzi subskrypcję,
    /// a wyliczanie trwa do zerwania połączenia.
    /// </summary>
    Task<IAsyncEnumerable<DockerEvent>> OpenEventsAsync(DateTimeOffset since, CancellationToken cancellationToken);
}
