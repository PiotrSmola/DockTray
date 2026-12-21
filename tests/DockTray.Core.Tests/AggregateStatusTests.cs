using DockTray.Core.State;

namespace DockTray.Core.Tests;

public class AggregateStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(EngineState.Unknown)]
    [InlineData(EngineState.Offline)]
    [InlineData(EngineState.Starting)]
    [InlineData(EngineState.AccessDenied)]
    [InlineData(EngineState.Unsupported)]
    public void Bez_silnika_nic_innego_sie_nie_liczy(EngineState engine) =>
        Assert.Equal(AggregateStatus.EngineOff, AggregateStatusCalculator.Calculate(engine, [Make.Container("a")], Now));

    [Fact]
    public void Bezczynny_gdy_nic_nie_dziala()
    {
        Assert.Equal(AggregateStatus.Idle, Calculate());
        Assert.Equal(AggregateStatus.Idle, Calculate(Make.Container("a", RunState.Exited, exitCode: 0, finishedAt: Now)));
    }

    [Fact]
    public void Dziala_gdy_nic_nie_jest_w_polowie() => Assert.Equal(
        AggregateStatus.Running,
        Calculate(Make.Container("a", project: "p"), Make.Container("b", project: "p"), Make.Container("luzem", RunState.Exited, exitCode: 0)));

    [Fact]
    public void Czesciowo_gdy_projekt_jest_niepelny() => Assert.Equal(
        AggregateStatus.Partial,
        Calculate(Make.Container("a", project: "p"), Make.Container("b", RunState.Exited, "p", exitCode: 0)));

    [Fact]
    public void Problem_gdy_unhealthy() => Assert.Equal(
        AggregateStatus.Problem,
        Calculate(Make.Container("a", health: HealthState.Unhealthy)));

    [Fact]
    public void Awaria_jest_problemem_tylko_przez_10_minut()
    {
        Assert.Equal(AggregateStatus.Problem, Calculate(Make.Container("a", RunState.Exited, exitCode: 1, finishedAt: Now.AddMinutes(-9))));
        Assert.Equal(AggregateStatus.Idle, Calculate(Make.Container("a", RunState.Exited, exitCode: 1, finishedAt: Now.AddMinutes(-11))));
    }

    [Fact]
    public void Celowe_zatrzymanie_z_kodem_143_nie_jest_problemem() => Assert.Equal(
        AggregateStatus.Idle,
        Calculate(Make.Container("a", RunState.Exited, exitCode: 143, finishedAt: Now) with { StoppedOnPurpose = true }));

    private static AggregateStatus Calculate(params ContainerInfo[] containers) =>
        AggregateStatusCalculator.Calculate(EngineState.Online, containers, Now);
}
