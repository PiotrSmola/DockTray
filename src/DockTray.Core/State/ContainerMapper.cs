using System.Collections.Immutable;
using System.Globalization;
using DockTray.Core.Docker;

namespace DockTray.Core.State;

/// <summary>Zamienia odpowiedzi Docker API na <see cref="ContainerInfo"/>.</summary>
public static class ContainerMapper
{
    private const string ProjectLabel = "com.docker.compose.project";
    private const string ServiceLabel = "com.docker.compose.service";
    private const string WorkingDirLabel = "com.docker.compose.project.working_dir";
    private const string DependsOnLabel = "com.docker.compose.depends_on";
    private const string OneOffLabel = "com.docker.compose.oneoff";

    public static ContainerInfo FromSummary(ContainerSummaryResponse dto, DateTimeOffset now)
    {
        var state = ParseState(dto.State);
        var parsed = StatusTextParser.Parse(dto.Status);
        var isActive = state is RunState.Running or RunState.Paused or RunState.Restarting;
        var since = parsed.Age is { } age ? now - age : (DateTimeOffset?)null;

        return WithLabels(
            new ContainerInfo
            {
                Id = dto.Id,
                Name = CleanName(dto.Names?.FirstOrDefault(), dto.Id),
                Image = CleanImage(dto.Image),
                State = state,
                Health = state == RunState.Running ? parsed.Health : HealthState.None,
                ExitCode = isActive ? null : parsed.ExitCode,
                StartedAt = isActive ? since : null,
                FinishedAt = isActive ? null : since,
                StoppedOnPurpose = !isActive && IsStopSignalExit(parsed.ExitCode, oomKilled: false),
                Ports = NormalizePorts((dto.Ports ?? []).Select(p => new PortBinding(p.PublicPort is > 0 ? p.PublicPort : null, p.PrivatePort, p.Type ?? "tcp"))),
            },
            dto.Labels);
    }

    /// <param name="stoppedOnPurpose">
    /// Czy widzieliśmy zatrzymanie w strumieniu zdarzeń; <c>null</c> = nie wiadomo, zgadujemy po kodzie wyjścia.
    /// </param>
    public static ContainerInfo FromInspect(ContainerInspectResponse dto, bool? stoppedOnPurpose)
    {
        var state = ParseState(dto.State?.Status);
        var isActive = state is RunState.Running or RunState.Paused or RunState.Restarting;
        var exitCode = isActive || state == RunState.Created ? (int?)null : dto.State?.ExitCode;

        return WithLabels(
            new ContainerInfo
            {
                Id = dto.Id,
                Name = CleanName(dto.Name, dto.Id),
                Image = CleanImage(dto.Config?.Image),
                State = state,
                Health = state == RunState.Running ? ParseHealth(dto.State?.Health?.Status) : HealthState.None,
                ExitCode = exitCode,
                StartedAt = isActive ? Meaningful(dto.State?.StartedAt) : null,
                FinishedAt = isActive ? null : Meaningful(dto.State?.FinishedAt),
                StoppedOnPurpose = !isActive && (stoppedOnPurpose ?? IsStopSignalExit(exitCode, dto.State?.OomKilled ?? false)),
                // Zatrzymany kontener nie ma aktywnych portów, ale w konfiguracji widać, jakie dostanie po starcie.
                Ports = NormalizePorts(PortsFromInspect(isActive ? dto.NetworkSettings?.Ports : dto.HostConfig?.PortBindings)),
            },
            dto.Config?.Labels);
    }

    /// <summary>130 = SIGINT, 137 = SIGKILL, 143 = SIGTERM: typowe kody po zwykłym <c>docker stop</c>.</summary>
    private static bool IsStopSignalExit(int? exitCode, bool oomKilled) => exitCode is 130 or 137 or 143 && !oomKilled;

    private static ContainerInfo WithLabels(ContainerInfo container, IReadOnlyDictionary<string, string>? labels)
    {
        if (labels is null
            || labels.GetValueOrDefault(ProjectLabel) is not { Length: > 0 } project
            || string.Equals(labels.GetValueOrDefault(OneOffLabel), "true", StringComparison.OrdinalIgnoreCase))
        {
            // Kontenery z "docker compose run" są jednorazowe – przełącznik projektu nie może ich wskrzeszać.
            return container;
        }

        return container with
        {
            ComposeProject = project,
            ComposeService = labels.GetValueOrDefault(ServiceLabel),
            ComposeWorkingDir = labels.GetValueOrDefault(WorkingDirLabel),
            DependsOn = ParseDependsOn(labels.GetValueOrDefault(DependsOnLabel)),
        };
    }

    /// <summary>Format etykiety: <c>db:service_healthy:false,cache:service_started:true</c>.</summary>
    public static ImmutableArray<ServiceDependency> ParseDependsOn(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return [];
        }

        var result = ImmutableArray.CreateBuilder<ServiceDependency>();
        foreach (var entry in label.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(':');
            if (parts[0].Length == 0)
            {
                continue;
            }

            var condition = parts.Length > 1 ? parts[1] : "";
            result.Add(new ServiceDependency(parts[0], condition switch
            {
                "service_healthy" => DependencyCondition.Healthy,
                "service_completed_successfully" => DependencyCondition.CompletedSuccessfully,
                _ => DependencyCondition.Started,
            }));
        }

        return result.ToImmutable();
    }

    public static RunState ParseState(string? state) => state switch
    {
        "running" => RunState.Running,
        "paused" => RunState.Paused,
        "restarting" => RunState.Restarting,
        "created" => RunState.Created,
        "dead" => RunState.Dead,
        _ => RunState.Exited,
    };

    private static HealthState ParseHealth(string? health) => health switch
    {
        "healthy" => HealthState.Healthy,
        "unhealthy" => HealthState.Unhealthy,
        "starting" => HealthState.Starting,
        _ => HealthState.None,
    };

    // Docker zwraca "0001-01-01T00:00:00Z", gdy kontener nigdy nie wystartował albo się nie zakończył.
    private static DateTimeOffset? Meaningful(DateTimeOffset? value) => value is { Year: > 1 } ? value : null;

    private static string CleanName(string? name, string id) =>
        name?.TrimStart('/') is { Length: > 0 } clean ? clean : id[..Math.Min(12, id.Length)];

    // Obraz bez taga (usunięty albo przebudowany) przychodzi jako sha256:<64 znaki>.
    private static string CleanImage(string? image)
    {
        const string prefix = "sha256:";
        if (string.IsNullOrEmpty(image))
        {
            return "?";
        }

        return image.StartsWith(prefix, StringComparison.Ordinal) && image.Length > prefix.Length + 12
            ? image.Substring(prefix.Length, 12)
            : image;
    }

    private static IEnumerable<PortBinding> PortsFromInspect(IReadOnlyDictionary<string, IReadOnlyList<HostPortResponse>?>? ports)
    {
        foreach (var (key, bindings) in ports ?? new Dictionary<string, IReadOnlyList<HostPortResponse>?>())
        {
            var parts = key.Split('/');
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var containerPort))
            {
                continue;
            }

            var protocol = parts.Length > 1 ? parts[1] : "tcp";
            if (bindings is null || bindings.Count == 0)
            {
                yield return new PortBinding(null, containerPort, protocol);
                continue;
            }

            foreach (var binding in bindings)
            {
                var hostPort = int.TryParse(binding.HostPort, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
                    ? parsed
                    : (int?)null;
                yield return new PortBinding(hostPort, containerPort, protocol);
            }
        }
    }

    // Każdy port przychodzi dwa razy, osobno dla IPv4 i IPv6.
    private static ImmutableArray<PortBinding> NormalizePorts(IEnumerable<PortBinding> ports) =>
        [.. ports.Distinct().OrderBy(p => p.HostPort is null).ThenBy(p => p.HostPort).ThenBy(p => p.ContainerPort)];
}
