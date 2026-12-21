using DockTray.FakeDocker;

// Użycie: DockTray.FakeDocker <nazwa pipe'a | ścieżka gniazda> [liczba dodatkowych kontenerów]
var address = args.Length > 0 ? args[0] : "docktray_fake";
await using var server = address.Contains('/') ? FakeDockerServer.OnSocket(address) : FakeDockerServer.OnPipe(address);
SampleData.Fill(server);

for (var i = 0; i < (args.Length > 1 ? int.Parse(args[1]) : 0); i++)
{
    server.Add(new FakeContainer { Name = $"dodatkowy-{i + 1:000}", State = i % 2 == 0 ? "running" : "exited" });
}

Console.WriteLine($"Fałszywy Docker działa: {address}. Ctrl+C kończy.");
var exit = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    exit.TrySetResult();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => exit.TrySetResult();
await exit.Task;
