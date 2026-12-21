namespace DockTray.FakeDocker;

/// <summary>Zestaw kontenerów z makiet w docs/design.</summary>
public static class SampleData
{
    public static void Fill(FakeDockerServer server)
    {
        static DateTimeOffset Ago(double hours) => DateTimeOffset.UtcNow.AddHours(-hours);

        server.Add(new FakeContainer { Name = "minio", Image = "minio/minio", State = "running", StartedAt = Ago(5.1), Ports = { [9001] = 9001 }, StopDelay = TimeSpan.FromSeconds(1) });

        foreach (var container in (FakeContainer[])
        [
            FakeContainer.Compose("sklep", "api", "sklep-api:dev", running: true, "db:service_started:false,cache:service_started:false", new() { [8080] = 80 }),
            FakeContainer.Compose("sklep", "db", "postgres:16", running: true, null, new() { [5432] = 5432 }),
            FakeContainer.Compose("sklep", "cache", "redis:7", running: true),
        ])
        {
            container.StartedAt = Ago(2.1);
            container.StartDelay = TimeSpan.FromMilliseconds(700);
            container.StopDelay = TimeSpan.FromMilliseconds(700);
            server.Add(container);
        }

        var web = server.Add(FakeContainer.Compose("blog", "web", "ghost:5", running: true, null, new() { [2368] = 2368 }));
        web.StartedAt = Ago(0.34);
        server.Add(FakeContainer.Compose("blog", "mail", "axllent/mailpit", running: false, null, new() { [8025] = 8025 }));

        server.Add(FakeContainer.Compose("ml-lab", "notebook", "jupyter/base-notebook", running: false, null, new() { [8888] = 8888 })).FinishedAt = Ago(26);
        server.Add(FakeContainer.Compose("ml-lab", "trainer", "pytorch/pytorch:2.5", running: false)).FinishedAt = Ago(26);

        server.Add(new FakeContainer { Name = "postgres-test", Image = "postgres:16", ExitCode = 1, FinishedAt = Ago(5), StartError = "driver failed programming external connectivity on endpoint postgres-test: Bind for 0.0.0.0:5432 failed: port is already allocated" });
    }
}
