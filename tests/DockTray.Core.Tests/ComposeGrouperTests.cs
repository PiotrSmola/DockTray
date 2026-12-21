using DockTray.Core.State;

namespace DockTray.Core.Tests;

public class ComposeGrouperTests
{
    [Fact]
    public void Dzieli_na_projekty_i_pojedyncze()
    {
        var grouped = ComposeGrouper.Group([
            Make.Container("web", project: "sklep"),
            Make.Container("samotny"),
            Make.Container("api", project: "sklep"),
            Make.Container("x", project: "Blog"),
        ]);

        Assert.Equal(["Blog", "sklep"], grouped.Projects.Select(p => p.Name));
        Assert.Equal(["api", "web"], grouped.Projects[1].Containers.Select(c => c.Name));
        Assert.Equal(["samotny"], grouped.Singles.Select(c => c.Name));
    }

    [Theory]
    [InlineData(RunState.Running, RunState.Running, GroupState.Running, 2)]
    [InlineData(RunState.Running, RunState.Exited, GroupState.Partial, 1)]
    [InlineData(RunState.Exited, RunState.Created, GroupState.Stopped, 0)]
    [InlineData(RunState.Paused, RunState.Restarting, GroupState.Running, 2)]
    public void Liczy_stan_projektu(RunState a, RunState b, GroupState expected, int running)
    {
        var project = Assert.Single(ComposeGrouper.Group([Make.Container("a", a, "p"), Make.Container("b", b, "p")]).Projects);

        Assert.Equal(expected, project.State);
        Assert.Equal(running, project.RunningCount);
    }

    [Fact]
    public void Zakonczona_migracja_nie_psuje_stanu_projektu()
    {
        ContainerInfo[] containers =
        [
            Make.Container("migrate", RunState.Exited, "p", exitCode: 0),
            Make.Container("api", RunState.Running, "p", dependsOn: "migrate:service_completed_successfully:false"),
        ];

        Assert.Equal(GroupState.Running, ComposeGrouper.Group(containers).Projects[0].State);

        // Bez działających usług projekt jest zatrzymany, nawet jeśli migracja się kiedyś udała.
        containers[1] = containers[1] with { State = RunState.Exited };
        Assert.Equal(GroupState.Stopped, ComposeGrouper.Group(containers).Projects[0].State);
    }

    [Fact]
    public void Ustala_kolejnosc_startu_z_depends_on()
    {
        var waves = ComposeGrouper.StartOrder([
            Make.Container("web", project: "p", dependsOn: "api:service_started:false"),
            Make.Container("api", project: "p", dependsOn: "db:service_healthy:true,cache:service_started:false"),
            Make.Container("db", project: "p"),
            Make.Container("cache", project: "p"),
        ]);

        Assert.Equal(["db,cache", "api", "web"], waves.Select(w => string.Join(',', w.Select(c => c.Name))));
    }

    [Fact]
    public void Cykl_i_nieznana_zaleznosc_nie_blokuja_startu()
    {
        var cycle = ComposeGrouper.StartOrder([
            Make.Container("a", project: "p", dependsOn: "b:service_started:false"),
            Make.Container("b", project: "p", dependsOn: "a:service_started:false"),
        ]);
        Assert.Equal(2, Assert.Single(cycle).Length);

        var missing = ComposeGrouper.StartOrder([Make.Container("a", project: "p", dependsOn: "usunieta:service_started:false")]);
        Assert.Single(Assert.Single(missing));
    }

    [Fact]
    public void Bez_etykiet_startuje_wszystko_naraz() =>
        Assert.Single(ComposeGrouper.StartOrder([Make.Container("a", project: "p"), Make.Container("b", project: "p")]));
}
