using System.Text.Json.Serialization;

namespace DockTray.Core.Docker;

public sealed record VersionResponse(
    [property: JsonPropertyName("Version")] string? Version,
    [property: JsonPropertyName("ApiVersion")] string? ApiVersion,
    [property: JsonPropertyName("Os")] string? Os);

public sealed record PortResponse(
    [property: JsonPropertyName("IP")] string? Ip,
    [property: JsonPropertyName("PrivatePort")] int PrivatePort,
    [property: JsonPropertyName("PublicPort")] int? PublicPort,
    [property: JsonPropertyName("Type")] string? Type);

public sealed record ContainerSummaryResponse(
    [property: JsonPropertyName("Id")] string Id,
    [property: JsonPropertyName("Names")] IReadOnlyList<string>? Names,
    [property: JsonPropertyName("Image")] string? Image,
    [property: JsonPropertyName("State")] string? State,
    [property: JsonPropertyName("Status")] string? Status,
    [property: JsonPropertyName("Labels")] IReadOnlyDictionary<string, string>? Labels,
    [property: JsonPropertyName("Ports")] IReadOnlyList<PortResponse>? Ports);

public sealed record HealthResponse(
    [property: JsonPropertyName("Status")] string? Status);

public sealed record ContainerStateResponse(
    [property: JsonPropertyName("Status")] string? Status,
    [property: JsonPropertyName("ExitCode")] int ExitCode,
    [property: JsonPropertyName("OOMKilled")] bool OomKilled,
    [property: JsonPropertyName("StartedAt")] DateTimeOffset? StartedAt,
    [property: JsonPropertyName("FinishedAt")] DateTimeOffset? FinishedAt,
    [property: JsonPropertyName("Health")] HealthResponse? Health);

public sealed record ContainerConfigResponse(
    [property: JsonPropertyName("Image")] string? Image,
    [property: JsonPropertyName("Labels")] IReadOnlyDictionary<string, string>? Labels);

public sealed record HostPortResponse(
    [property: JsonPropertyName("HostIp")] string? HostIp,
    [property: JsonPropertyName("HostPort")] string? HostPort);

public sealed record NetworkSettingsResponse(
    [property: JsonPropertyName("Ports")] IReadOnlyDictionary<string, IReadOnlyList<HostPortResponse>?>? Ports);

public sealed record HostConfigResponse(
    [property: JsonPropertyName("PortBindings")] IReadOnlyDictionary<string, IReadOnlyList<HostPortResponse>?>? PortBindings);

public sealed record ContainerInspectResponse(
    [property: JsonPropertyName("Id")] string Id,
    [property: JsonPropertyName("Name")] string? Name,
    [property: JsonPropertyName("State")] ContainerStateResponse? State,
    [property: JsonPropertyName("Config")] ContainerConfigResponse? Config,
    [property: JsonPropertyName("NetworkSettings")] NetworkSettingsResponse? NetworkSettings,
    [property: JsonPropertyName("HostConfig")] HostConfigResponse? HostConfig = null);

public sealed record EventActorResponse(
    [property: JsonPropertyName("ID")] string? Id,
    [property: JsonPropertyName("Attributes")] IReadOnlyDictionary<string, string>? Attributes);

public sealed record EventResponse(
    [property: JsonPropertyName("Type")] string? Type,
    [property: JsonPropertyName("Action")] string? Action,
    [property: JsonPropertyName("Actor")] EventActorResponse? Actor,
    [property: JsonPropertyName("time")] long Time);

public sealed record ErrorResponse(
    [property: JsonPropertyName("message")] string? Message);
