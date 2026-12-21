using System.Net;

namespace DockTray.Core.Docker;

/// <summary>Docker odpowiedział błędem. <see cref="Exception.Message"/> to pole <c>message</c> z odpowiedzi.</summary>
public sealed class DockerApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

public enum DockerConnectionFailure
{
    /// <summary>Brak pipe'a/gniazda albo nikt nie odpowiada.</summary>
    Offline,

    /// <summary>Pipe/gniazdo istnieje, ale użytkownik nie ma do niego praw.</summary>
    AccessDenied,

    /// <summary>DOCKER_HOST wskazuje na nieobsługiwany schemat.</summary>
    UnsupportedEndpoint,
}

/// <summary>Nie udało się połączyć z silnikiem Dockera.</summary>
public sealed class DockerConnectionException(DockerConnectionFailure failure, string message, Exception? inner = null)
    : IOException(message, inner)
{
    public DockerConnectionFailure Failure { get; } = failure;
}
