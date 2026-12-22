using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace DockTray.FakeDocker;

/// <summary>
/// Fałszywy Docker Engine API na named pipe albo gnieździe unixowym: prosty HTTP/1.1, stan w pamięci i strumień /events.
/// Pozwala testować klienta i interfejs bez prawdziwego Dockera.
/// </summary>
public sealed class FakeDockerServer : IAsyncDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ConcurrentDictionary<Guid, Channel<string>> _subscribers = new();
    private readonly List<(DateTimeOffset At, string Json)> _history = [];
    private readonly ConcurrentDictionary<Stream, byte> _connections = new();
    private readonly Lock _gate = new();
    private readonly List<FakeContainer> _containers = [];
    private readonly Task _accept;
    private readonly Socket? _listener;

    private FakeDockerServer(string address, bool usePipe, params FakeContainer[] containers)
    {
        Address = address;
        _containers.AddRange(containers);
        if (usePipe)
        {
            _accept = Task.WhenAll(Enumerable.Range(0, 8).Select(_ => AcceptPipesAsync(address)));
        }
        else
        {
            File.Delete(address);
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(address));
            _listener.Listen(64);
            _accept = AcceptSocketsAsync(_listener);
        }
    }

    public string Address { get; }

    public string ApiVersion { get; set; } = "1.51";

    public string Os { get; set; } = "linux";

    /// <summary>Gdy ustawione, każde żądanie dostaje ten kod – tak odpowiada Docker Desktop w trakcie startu.</summary>
    public int? FailWithStatus { get; set; }

    /// <summary>Gdy <c>true</c>, żądania (poza /events) nigdy nie dostają odpowiedzi.</summary>
    public bool Hang { get; set; }

    /// <summary>Tyle kolejnych odczytów kontenera skończy się błędem 500.</summary>
    public int FailedInspects;

    /// <summary>Kod, z jakim kontenery kończą się po zatrzymaniu.</summary>
    public int StopExitCode { get; set; } = 143;

    /// <summary>Wszystkie obsłużone żądania, np. <c>POST /containers/abc/start</c> (bez prefiksu wersji).</summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    public int EventSubscribers => _subscribers.Count;

    /// <param name="name">Nazwa pipe'a.</param>
    /// <param name="containers">Kontenery widoczne od pierwszego żądania. Dodane później klient łączący się od razu mógłby przegapić.</param>
    public static FakeDockerServer OnPipe(string name, params FakeContainer[] containers) => new(name, usePipe: true, containers);

    public static FakeDockerServer OnSocket(string path) => new(path, usePipe: false);

    public FakeContainer Add(FakeContainer container, bool announce = false)
    {
        lock (_gate)
        {
            _containers.Add(container);
        }

        if (announce)
        {
            Emit(container, "create");
        }

        return container;
    }

    public FakeContainer Find(string name)
    {
        lock (_gate)
        {
            return _containers.First(c => c.Name == name || c.Id == name || c.Id.StartsWith(name, StringComparison.Ordinal));
        }
    }

    public void Remove(FakeContainer container, bool announce = true)
    {
        lock (_gate)
        {
            _containers.Remove(container);
        }

        if (announce)
        {
            Emit(container, "destroy");
        }
    }

    public void Start(FakeContainer container)
    {
        container.State = "running";
        container.StartedAt = DateTimeOffset.UtcNow;
        container.Health = container.HealthyAfter is null ? null : "starting";
        Emit(container, "start");

        if (container.HealthyAfter is { } delay)
        {
            _ = Later(delay, () =>
            {
                container.Health = "healthy";
                Emit(container, "health_status: healthy");
            });
        }

        if (container.ExitsAfterStartWith is { } code)
        {
            _ = Later(TimeSpan.FromMilliseconds(100), () => Die(container, code));
        }
    }

    /// <summary>Kontener kończy się sam z siebie.</summary>
    public void Die(FakeContainer container, int exitCode)
    {
        container.State = "exited";
        container.ExitCode = exitCode;
        container.Health = null;
        container.FinishedAt = DateTimeOffset.UtcNow;
        Emit(container, "die", ("exitCode", exitCode.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Zatrzymanie przez użytkownika, z taką samą kolejnością zdarzeń jak w prawdziwym Dockerze.</summary>
    public void Stop(FakeContainer container, int exitCode = 143)
    {
        Emit(container, "kill", ("signal", "15"));
        Die(container, exitCode);
        Emit(container, "stop");
    }

    public void SetHealth(FakeContainer container, string health)
    {
        container.Health = health;
        Emit(container, "health_status: " + health);
    }

    /// <summary>Zrywa wszystkie połączenia, tak jak restart Docker Desktop.</summary>
    public void DropConnections()
    {
        foreach (var stream in _connections.Keys)
        {
            stream.Dispose();
        }
    }

    public void Emit(FakeContainer container, string action, params (string Key, string Value)[] attributes)
    {
        var details = new JsonObject { ["name"] = container.Name, ["image"] = container.Image };
        foreach (var (key, value) in attributes)
        {
            details[key] = value;
        }

        var now = DateTimeOffset.UtcNow;
        var json = new JsonObject
        {
            ["Type"] = "container",
            ["Action"] = action,
            ["Actor"] = new JsonObject { ["ID"] = container.Id, ["Attributes"] = details },
            ["time"] = now.ToUnixTimeSeconds(),
        }.ToJsonString();

        lock (_gate)
        {
            _history.Add((now, json));
            foreach (var subscriber in _subscribers.Values)
            {
                subscriber.Writer.TryWrite(json);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdown.CancelAsync();
        _listener?.Dispose();
        DropConnections();
        await _accept.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_listener is not null)
        {
            File.Delete(Address);
        }
    }

    private async Task Later(TimeSpan delay, Action action)
    {
        await Task.Delay(delay, _shutdown.Token);
        action();
    }

    private async Task AcceptPipesAsync(string name)
    {
        while (!_shutdown.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(
                name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            try
            {
                await pipe.WaitForConnectionAsync(_shutdown.Token);
            }
            catch (Exception)
            {
                await pipe.DisposeAsync();
                if (_shutdown.IsCancellationRequested)
                {
                    return;
                }

                continue;
            }

            _ = ServeAsync(pipe);
        }
    }

    private async Task AcceptSocketsAsync(Socket listener)
    {
        while (!_shutdown.IsCancellationRequested)
        {
            Socket client;
            try
            {
                client = await listener.AcceptAsync(_shutdown.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = ServeAsync(new NetworkStream(client, ownsSocket: true));
        }
    }

    private async Task ServeAsync(Stream stream)
    {
        _connections[stream] = 0;
        try
        {
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            while (await reader.ReadLineAsync(_shutdown.Token) is { Length: > 0 } requestLine)
            {
                while (await reader.ReadLineAsync(_shutdown.Token) is { Length: > 0 })
                {
                    // Klient nie wysyła treści, więc nagłówki nas nie interesują.
                }

                var parts = requestLine.Split(' ');
                await HandleAsync(stream, parts[0], parts[1]);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or SocketException or InvalidOperationException)
        {
            // Klient się rozłączył albo test zerwał połączenie.
        }
        finally
        {
            _connections.TryRemove(stream, out _);
            await stream.DisposeAsync();
        }
    }

    private async Task HandleAsync(Stream stream, string method, string target)
    {
        var (path, query) = SplitTarget(target);
        Requests.Enqueue($"{method} {path}");

        if (path.StartsWith("/_fake/", StringComparison.Ordinal))
        {
            HandleControl(path);
            await RespondAsync(stream, 204, null);
            return;
        }

        if (FailWithStatus is { } status)
        {
            await RespondAsync(stream, status, Error("Docker Desktop is starting"));
            return;
        }

        if (Hang && path != "/events")
        {
            await Task.Delay(Timeout.Infinite, _shutdown.Token);
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        switch (method, segments)
        {
            case ("GET", ["_ping"]):
                await RespondAsync(stream, 200, "OK");
                break;
            case ("GET", ["version"]):
                await RespondAsync(stream, 200, new JsonObject { ["Version"] = "29.0.0-fake", ["ApiVersion"] = ApiVersion, ["Os"] = Os }.ToJsonString());
                break;
            case ("GET", ["events"]):
                await StreamEventsAsync(stream, query);
                break;
            case ("GET", ["containers", "json"]):
                await RespondAsync(stream, 200, ListJson());
                break;
            case (_, ["containers", var id, var action]):
                await HandleContainerAsync(stream, id, action);
                break;
            default:
                await RespondAsync(stream, 404, Error("page not found"));
                break;
        }
    }

    private async Task HandleContainerAsync(Stream stream, string id, string action)
    {
        FakeContainer? container;
        lock (_gate)
        {
            container = _containers.FirstOrDefault(c => c.Id == id || c.Name == id);
        }

        if (container is null)
        {
            await RespondAsync(stream, 404, Error("No such container: " + id));
            return;
        }

        switch (action)
        {
            case "json" when Interlocked.Decrement(ref FailedInspects) >= 0:
                await RespondAsync(stream, 500, Error("inspect failed"));
                break;

            case "json":
                await RespondAsync(stream, 200, InspectJson(container).ToJsonString());
                break;

            case "start" when container.State == "running":
            case "stop" when container.State != "running":
                await RespondAsync(stream, 304, null);
                break;

            case "start":
                await Task.Delay(container.StartDelay, _shutdown.Token);
                if (container.StartError is { } error)
                {
                    await RespondAsync(stream, 500, Error(error));
                    break;
                }

                Start(container);
                await RespondAsync(stream, 204, null);
                break;

            case "stop":
                await Task.Delay(container.StopDelay, _shutdown.Token);
                Stop(container, StopExitCode);
                await RespondAsync(stream, 204, null);
                break;

            case "restart":
                await Task.Delay(container.StopDelay, _shutdown.Token);
                if (container.State == "running")
                {
                    Stop(container);
                }

                Start(container);
                Emit(container, "restart");
                await RespondAsync(stream, 204, null);
                break;

            default:
                await RespondAsync(stream, 404, Error("page not found"));
                break;
        }
    }

    // Sterowanie z zewnątrz (testy interfejsu): POST /_fake/die/<nazwa>/<kod>, /_fake/unhealthy/<nazwa>, /_fake/drop itd.
    private void HandleControl(string path)
    {
        switch (path.Split('/', StringSplitOptions.RemoveEmptyEntries)[1..])
        {
            case ["die", var name, var code]:
                Die(Find(name), int.Parse(code, CultureInfo.InvariantCulture));
                break;
            case ["start", var name]:
                Start(Find(name));
                break;
            case ["stop", var name]:
                Stop(Find(name));
                break;
            case ["health", var name, var health]:
                SetHealth(Find(name), health);
                break;
            case ["remove", var name]:
                Remove(Find(name));
                break;
            case ["drop"]:
                DropConnections();
                break;
        }
    }

    private async Task StreamEventsAsync(Stream stream, Dictionary<string, string> query)
    {
        var key = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<string>();

        var actions = query.TryGetValue("filters", out var filters)
            ? JsonNode.Parse(filters)?["event"]?.AsArray().Select(n => (string)n!).ToArray()
            : null;

        lock (_gate)
        {
            if (query.TryGetValue("since", out var since))
            {
                var from = DateTimeOffset.FromUnixTimeSeconds(long.Parse(since, CultureInfo.InvariantCulture));
                foreach (var (at, json) in _history)
                {
                    if (at >= from)
                    {
                        channel.Writer.TryWrite(json);
                    }
                }
            }

            _subscribers[key] = channel;
        }

        try
        {
            await WriteAsync(stream, "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nTransfer-Encoding: chunked\r\n\r\n");

            // Rozłączenie klienta widać dopiero przy odczycie.
            using var disconnected = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
            _ = WatchDisconnectAsync(stream, disconnected);

            await foreach (var json in channel.Reader.ReadAllAsync(disconnected.Token))
            {
                var action = (string)JsonNode.Parse(json)!["Action"]!;
                if (actions is null || actions.Any(a => action.StartsWith(a, StringComparison.Ordinal)))
                {
                    var line = json + "\n";
                    await WriteAsync(stream, $"{Encoding.UTF8.GetByteCount(line):x}\r\n{line}\r\n");
                }
            }
        }
        finally
        {
            _subscribers.TryRemove(key, out _);
        }
    }

    private static async Task WatchDisconnectAsync(Stream stream, CancellationTokenSource disconnected)
    {
        try
        {
            _ = await stream.ReadAsync(new byte[1]);
            await disconnected.CancelAsync();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            try
            {
                await disconnected.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
                // Strumień już się skończył.
            }
        }
    }

    private string ListJson()
    {
        lock (_gate)
        {
            return new JsonArray([.. _containers.Select(SummaryJson)]).ToJsonString();
        }
    }

    private static JsonObject SummaryJson(FakeContainer c)
    {
        var running = c.State == "running";
        return new JsonObject
        {
            ["Id"] = c.Id,
            ["Names"] = new JsonArray("/" + c.Name),
            ["Image"] = c.Image,
            ["State"] = c.State,
            ["Status"] = StatusText(c),
            ["Labels"] = LabelsJson(c),
            ["Ports"] = new JsonArray([.. (running ? c.Ports : []).SelectMany(p => new[] { "0.0.0.0", "::" }.Select(ip => new JsonObject
            {
                ["IP"] = ip,
                ["PrivatePort"] = p.Value,
                ["PublicPort"] = p.Key,
                ["Type"] = "tcp",
            }))]),
        };
    }

    private static JsonObject InspectJson(FakeContainer c)
    {
        JsonObject Bindings() => new(c.Ports.Select(p => KeyValuePair.Create<string, JsonNode?>(
            p.Value.ToString(CultureInfo.InvariantCulture) + "/tcp",
            new JsonArray(new JsonObject { ["HostIp"] = "0.0.0.0", ["HostPort"] = p.Key.ToString(CultureInfo.InvariantCulture) }))));

        return new JsonObject
        {
            ["Id"] = c.Id,
            ["Name"] = "/" + c.Name,
            ["State"] = new JsonObject
            {
                ["Status"] = c.State,
                ["ExitCode"] = c.State == "running" ? 0 : c.ExitCode,
                ["OOMKilled"] = c.OomKilled,
                ["StartedAt"] = c.StartedAt.ToString("O", CultureInfo.InvariantCulture),
                ["FinishedAt"] = c.State == "running" ? "0001-01-01T00:00:00Z" : c.FinishedAt.ToString("O", CultureInfo.InvariantCulture),
                ["Health"] = c.Health is null ? null : new JsonObject { ["Status"] = c.Health },
            },
            ["Config"] = new JsonObject { ["Image"] = c.Image, ["Labels"] = LabelsJson(c) },
            ["NetworkSettings"] = new JsonObject { ["Ports"] = c.State == "running" ? Bindings() : [] },
            ["HostConfig"] = new JsonObject { ["PortBindings"] = Bindings() },
        };
    }

    private static JsonObject LabelsJson(FakeContainer c) => new(c.Labels.Select(l => KeyValuePair.Create<string, JsonNode?>(l.Key, l.Value)));

    private static string StatusText(FakeContainer c) => c.State switch
    {
        "running" => $"Up {Duration(DateTimeOffset.UtcNow - c.StartedAt)}{(c.Health is null ? "" : c.Health == "starting" ? " (health: starting)" : $" ({c.Health})")}",
        "created" => "Created",
        _ => $"Exited ({c.ExitCode}) {Duration(DateTimeOffset.UtcNow - c.FinishedAt)} ago",
    };

    // Ten sam format co w Dockerze (go-units HumanDuration).
    private static string Duration(TimeSpan span) => span switch
    {
        { TotalSeconds: < 1 } => "Less than a second",
        { TotalSeconds: < 2 } => "1 second",
        { TotalSeconds: < 60 } => $"{(int)span.TotalSeconds} seconds",
        { TotalMinutes: < 2 } => "About a minute",
        { TotalMinutes: < 60 } => $"{(int)span.TotalMinutes} minutes",
        { TotalHours: < 2 } => "About an hour",
        { TotalHours: < 48 } => $"{(int)span.TotalHours} hours",
        { TotalDays: < 14 } => $"{(int)span.TotalDays} days",
        _ => $"{(int)(span.TotalDays / 7)} weeks",
    };

    private static string Error(string message) => new JsonObject { ["message"] = message }.ToJsonString();

    private static async Task RespondAsync(Stream stream, int status, string? body)
    {
        var bytes = Encoding.UTF8.GetByteCount(body ?? "");
        var length = status is 204 or 304 ? "" : $"Content-Length: {bytes}\r\n";
        await WriteAsync(stream, $"HTTP/1.1 {status} Fake\r\nContent-Type: application/json\r\nDate: {DateTimeOffset.UtcNow:R}\r\n{length}\r\n{body}");
    }

    private static async Task WriteAsync(Stream stream, string text)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
        await stream.FlushAsync();
    }

    private static (string Path, Dictionary<string, string> Query) SplitTarget(string target)
    {
        var split = target.Split('?', 2);
        var path = split[0];
        if (path.StartsWith("/v1.", StringComparison.Ordinal))
        {
            path = path[path.IndexOf('/', 1)..];
        }

        var query = (split.Length > 1 ? split[1] : "")
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p.Length > 1 ? p[1] : ""));
        return (path, query);
    }
}
