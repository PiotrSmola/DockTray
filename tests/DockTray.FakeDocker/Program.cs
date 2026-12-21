using System.Diagnostics;
using DockTray.FakeDocker;

// Użycie: DockTray.FakeDocker <nazwa pipe'a | ścieżka gniazda> [liczba dodatkowych kontenerów] [--delay <sekundy>]
// Skopiowany jako docker.exe udaje też CLI Docker Desktop: „docker desktop start --detach” i „docker desktop stop”.
const string StopSignal = @"Local\DockTray.FakeDocker.Stop";

if (args is ["desktop", var command, ..])
{
    if (command == "start")
    {
        // Prawdziwy silnik też odpowiada dopiero po chwili.
        using var engine = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["docker_engine", "0", "--delay", "4"]) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
    }
    else if (command == "stop" && OperatingSystem.IsWindows() && EventWaitHandle.TryOpenExisting(StopSignal, out var signal))
    {
        signal.Set();
        signal.Dispose();
    }

    return;
}

if (Array.IndexOf(args, "--delay") is > 0 and var index)
{
    await Task.Delay(TimeSpan.FromSeconds(int.Parse(args[index + 1])));
}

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

if (OperatingSystem.IsWindows())
{
    var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopSignal);
    ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => exit.TrySetResult(), null, Timeout.Infinite, executeOnlyOnce: true);
}

await exit.Task;
