using System.Globalization;
using System.IO.Pipes;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace DockTray.Core.Docker;

/// <summary>Minimalny klient Docker Engine API: HTTP po named pipe albo gnieździe unixowym, bez docker.exe.</summary>
public sealed class DockerApiClient : IDockerClient, IDisposable
{
    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StopMargin = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PipeConnectTimeout = TimeSpan.FromSeconds(2);

    // Filtr po stronie silnika. Bez listy akcji każdy healthcheck (exec_create, exec_start, exec_die) budziłby aplikację.
    // Docker dopasowuje "health_status" po prefiksie, więc łapie też "health_status: healthy".
    private static readonly string EventsFilter = Uri.EscapeDataString(
        """{"type":["container"],"event":["create","destroy","start","die","kill","stop","pause","unpause","restart","rename","oom","health_status"]}""");

    private readonly DockerEndpoint _endpoint;
    private readonly HttpClient _http;
    private readonly TimeSpan _requestTimeout;
    private volatile string _prefix = "";

    public DockerApiClient(DockerEndpoint endpoint, TimeSpan? requestTimeout = null)
    {
        _endpoint = endpoint;
        _requestTimeout = requestTimeout ?? DefaultRequestTimeout;
        _http = new HttpClient(new SocketsHttpHandler
        {
            ConnectCallback = ConnectAsync,
            UseProxy = false, // HTTP_PROXY nie może przechwycić ruchu do lokalnego pipe'a
            UseCookies = false,
            AllowAutoRedirect = false,
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
        })
        {
            BaseAddress = new Uri("http://docker/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    public async Task<PingResult> PingAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, "/_ping", _requestTimeout, cancellationToken).ConfigureAwait(false);
        return new PingResult(response.Headers.Date ?? DateTimeOffset.UtcNow);
    }

    public async Task<VersionResponse> GetVersionAsync(CancellationToken cancellationToken)
    {
        _prefix = "";
        var version = await GetAsync("/version", DockerJsonContext.Default.VersionResponse, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(version.ApiVersion))
        {
            _prefix = "/v" + version.ApiVersion;
        }

        return version;
    }

    public async Task<IReadOnlyList<ContainerSummaryResponse>> ListContainersAsync(CancellationToken cancellationToken) =>
        await GetAsync(_prefix + "/containers/json?all=true", DockerJsonContext.Default.ListContainerSummaryResponse, cancellationToken)
            .ConfigureAwait(false);

    public Task<ContainerInspectResponse> InspectContainerAsync(string id, CancellationToken cancellationToken) =>
        GetAsync($"{_prefix}/containers/{Uri.EscapeDataString(id)}/json", DockerJsonContext.Default.ContainerInspectResponse, cancellationToken);

    public Task StartContainerAsync(string id, CancellationToken cancellationToken) =>
        PostAsync($"{_prefix}/containers/{Uri.EscapeDataString(id)}/start", StartTimeout, cancellationToken);

    // Docker trzyma żądanie stop/restart aż do zatrzymania kontenera, więc limit czasu musi być dłuższy niż t.
    public Task StopContainerAsync(string id, int timeoutSeconds, CancellationToken cancellationToken) =>
        PostAsync(
            string.Create(CultureInfo.InvariantCulture, $"{_prefix}/containers/{Uri.EscapeDataString(id)}/stop?t={timeoutSeconds}"),
            TimeSpan.FromSeconds(timeoutSeconds) + StopMargin,
            cancellationToken);

    public Task RestartContainerAsync(string id, int timeoutSeconds, CancellationToken cancellationToken) =>
        PostAsync(
            string.Create(CultureInfo.InvariantCulture, $"{_prefix}/containers/{Uri.EscapeDataString(id)}/restart?t={timeoutSeconds}"),
            TimeSpan.FromSeconds(timeoutSeconds) + StopMargin,
            cancellationToken);

    public async Task<IAsyncEnumerable<DockerEvent>> OpenEventsAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"{_prefix}/events?since={since.ToUnixTimeSeconds()}&filters={EventsFilter}");

        // Silnik odsyła nagłówki od razu po subskrypcji, więc limit dotyczy tylko otwarcia, nie samego strumienia.
        var response = await SendAsync(HttpMethod.Get, path, _requestTimeout, cancellationToken).ConfigureAwait(false);
        return ReadEventsAsync(response, cancellationToken);
    }

    public void Dispose() => _http.Dispose();

    private static async IAsyncEnumerable<DockerEvent> ReadEventsAsync(
        HttpResponseMessage response,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using (response)
        {
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var reader = new StreamReader(stream);

            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (ParseEvent(line) is { } parsed)
                {
                    yield return parsed;
                }
            }
        }
    }

    internal static DockerEvent? ParseEvent(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        EventResponse? dto;
        try
        {
            dto = JsonSerializer.Deserialize(line, DockerJsonContext.Default.EventResponse);
        }
        catch (JsonException)
        {
            return null;
        }

        if (dto is not { Action: { Length: > 0 } action, Actor.Id: { Length: > 0 } id })
        {
            return null;
        }

        // "health_status: healthy" i "exec_create: sh -c ..." mają treść po dwukropku.
        var colon = action.IndexOf(':');
        var name = colon < 0 ? action : action[..colon];

        return new DockerEvent(
            id,
            name,
            dto.Actor.Attributes?.GetValueOrDefault("name"),
            ParseInt(dto.Actor.Attributes?.GetValueOrDefault("exitCode")),
            ParseInt(dto.Actor.Attributes?.GetValueOrDefault("signal")));
    }

    private static int? ParseInt(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    private async Task<T> GetAsync<T>(string path, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_requestTimeout);
        try
        {
            using var response = await SendAsync(HttpMethod.Get, path, _requestTimeout, cancellationToken).ConfigureAwait(false);
            return await response.Content.ReadFromJsonAsync(typeInfo, timeout.Token).ConfigureAwait(false)
                ?? throw new DockerApiException(response.StatusCode, "Docker zwrócił pustą odpowiedź.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw TimeoutFailure(path);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException and not DockerConnectionException)
        {
            throw MapConnectionFailure(ex);
        }
        catch (JsonException ex)
        {
            throw new DockerApiException(HttpStatusCode.OK, "Nie udało się odczytać odpowiedzi Dockera: " + ex.Message);
        }
    }

    private async Task PostAsync(string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, path, timeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Wysyła żądanie i czeka na nagłówki. 304 (już działa / już zatrzymany) traktuje jak sukces.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        HttpResponseMessage? response = null;
        try
        {
            using var request = new HttpRequestMessage(method, path);
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);

            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotModified)
            {
                var ok = response;
                response = null;
                return ok;
            }

            var body = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
            throw new DockerApiException(response.StatusCode, ReadErrorMessage(body, response));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw TimeoutFailure(path);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException and not DockerConnectionException)
        {
            throw MapConnectionFailure(ex);
        }
        finally
        {
            response?.Dispose();
        }
    }

    private static string ReadErrorMessage(string body, HttpResponseMessage response)
    {
        try
        {
            if (JsonSerializer.Deserialize(body, DockerJsonContext.Default.ErrorResponse)?.Message is { Length: > 0 } message)
            {
                return message;
            }
        }
        catch (JsonException)
        {
            // Docker Desktop przy starcie potrafi odpowiedzieć zwykłym tekstem.
        }

        return string.IsNullOrWhiteSpace(body) ? $"HTTP {(int)response.StatusCode}" : body.Trim();
    }

    private static DockerConnectionException TimeoutFailure(string path) =>
        new(DockerConnectionFailure.Offline, $"Docker nie odpowiedział w wyznaczonym czasie ({path.Split('?')[0]}).");

    private static DockerConnectionException MapConnectionFailure(Exception exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            switch (ex)
            {
                case DockerConnectionException known:
                    return known;
                case UnauthorizedAccessException:
                case SocketException { SocketErrorCode: SocketError.AccessDenied }:
                    return new DockerConnectionException(DockerConnectionFailure.AccessDenied, ex.Message, exception);
            }
        }

        return new DockerConnectionException(DockerConnectionFailure.Offline, exception.Message, exception);
    }

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken) => _endpoint.Kind switch
    {
        DockerEndpointKind.NamedPipe => await ConnectPipeAsync(_endpoint.Addresses[0], cancellationToken).ConfigureAwait(false),
        DockerEndpointKind.UnixSocket => await ConnectSocketAsync(_endpoint.Addresses, cancellationToken).ConfigureAwait(false),
        _ => throw new DockerConnectionException(
            DockerConnectionFailure.UnsupportedEndpoint,
            "Nieobsługiwany adres w DOCKER_HOST: " + _endpoint.Addresses[0]),
    };

    private static async Task<Stream> ConnectPipeAsync(string name, CancellationToken cancellationToken)
    {
        // Gdy pipe'a nie ma, ConnectAsync aktywnie czeka do limitu i zużywa CPU. Najpierw sprawdzamy listę pipe'ów.
        if (OperatingSystem.IsWindows() && !PipeExists(name))
        {
            throw new DockerConnectionException(DockerConnectionFailure.Offline, $@"Brak pipe'a \\.\pipe\{name}.");
        }

        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(PipeConnectTimeout, cancellationToken).ConfigureAwait(false);
            return pipe;
        }
        catch (Exception ex)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            if (ex is TimeoutException or FileNotFoundException)
            {
                throw new DockerConnectionException(DockerConnectionFailure.Offline, ex.Message, ex);
            }

            throw;
        }
    }

    private static bool PipeExists(string name)
    {
        try
        {
            return Directory.EnumerateFiles(@"\\.\pipe\", name).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Nazwy innych pipe'ów bywają nietypowe; w razie wątpliwości po prostu próbujemy się połączyć.
            return true;
        }
    }

    private static async Task<Stream> ConnectSocketAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        DockerConnectionException? failure = null;

        foreach (var path in paths)
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                var kind = ex.SocketErrorCode == SocketError.AccessDenied
                    ? DockerConnectionFailure.AccessDenied
                    : DockerConnectionFailure.Offline;

                // Brak uprawnień mówi użytkownikowi więcej niż brak pliku w następnym miejscu.
                if (failure is null || kind == DockerConnectionFailure.AccessDenied)
                {
                    failure = new DockerConnectionException(kind, $"{path}: {ex.Message}", ex);
                }
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw failure ?? new DockerConnectionException(DockerConnectionFailure.Offline, "Brak gniazda Dockera.");
    }
}
