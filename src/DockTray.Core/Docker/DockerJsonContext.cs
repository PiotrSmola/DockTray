using System.Text.Json.Serialization;

namespace DockTray.Core.Docker;

[JsonSerializable(typeof(VersionResponse))]
[JsonSerializable(typeof(List<ContainerSummaryResponse>))]
[JsonSerializable(typeof(ContainerInspectResponse))]
[JsonSerializable(typeof(EventResponse))]
[JsonSerializable(typeof(ErrorResponse))]
public sealed partial class DockerJsonContext : JsonSerializerContext;
