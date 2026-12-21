namespace DockTray.FakeDocker;

/// <summary>Kontener w fałszywym silniku. Pola można zmieniać w trakcie testu.</summary>
public sealed class FakeContainer
{
    public string Id { get; init; } = Convert.ToHexStringLower(Guid.NewGuid().ToByteArray()) + Convert.ToHexStringLower(Guid.NewGuid().ToByteArray());

    public required string Name { get; init; }

    public string Image { get; init; } = "alpine:latest";

    public string State { get; set; } = "exited";

    public int ExitCode { get; set; }

    public string? Health { get; set; }

    public bool OomKilled { get; set; }

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow.AddHours(-2);

    public DateTimeOffset FinishedAt { get; set; } = DateTimeOffset.UtcNow.AddDays(-3);

    public Dictionary<string, string> Labels { get; init; } = [];

    /// <summary>Port hosta → port kontenera.</summary>
    public Dictionary<int, int> Ports { get; init; } = [];

    /// <summary>Komunikat błędu zwracany przez <c>/start</c>, np. zajęty port.</summary>
    public string? StartError { get; set; }

    public TimeSpan StartDelay { get; set; }

    public TimeSpan StopDelay { get; set; }

    /// <summary>Healthcheck: po starcie „starting”, a po tym czasie „healthy”.</summary>
    public TimeSpan? HealthyAfter { get; init; }

    /// <summary>Kontener po starcie sam się kończy z tym kodem.</summary>
    public int? ExitsAfterStartWith { get; init; }

    public static FakeContainer Compose(string project, string service, string image, bool running, string? dependsOn = null, Dictionary<int, int>? ports = null, string? workingDir = null)
    {
        var container = new FakeContainer
        {
            Name = $"{project}-{service}-1",
            Image = image,
            State = running ? "running" : "exited",
            Ports = ports ?? [],
        };
        container.Labels["com.docker.compose.project"] = project;
        container.Labels["com.docker.compose.service"] = service;
        container.Labels["com.docker.compose.project.working_dir"] = workingDir ?? $@"D:\projekty\{project}";
        container.Labels["com.docker.compose.oneoff"] = "False";
        container.Labels["com.docker.compose.depends_on"] = dependsOn ?? "";
        return container;
    }
}
