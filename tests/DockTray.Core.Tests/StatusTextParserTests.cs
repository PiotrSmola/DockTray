using DockTray.Core.State;

namespace DockTray.Core.Tests;

public class StatusTextParserTests
{
    [Theory]
    [InlineData("Up 2 hours", null, HealthState.None, 7200)]
    [InlineData("Up About an hour (healthy)", null, HealthState.Healthy, 3600)]
    [InlineData("Up Less than a second (health: starting)", null, HealthState.Starting, 0)]
    [InlineData("Up 34 seconds (unhealthy)", null, HealthState.Unhealthy, 34)]
    [InlineData("Up 5 minutes (Paused)", null, HealthState.None, 300)]
    [InlineData("Exited (0) 3 days ago", 0, HealthState.None, 259200)]
    [InlineData("Exited (137) About a minute ago", 137, HealthState.None, 60)]
    [InlineData("Exited (-1) 2 weeks ago", -1, HealthState.None, 1209600)]
    [InlineData("Restarting (1) 5 seconds ago", 1, HealthState.None, 5)]
    [InlineData("Created", null, HealthState.None, null)]
    [InlineData("", null, HealthState.None, null)]
    public void Rozbiera_tekst_statusu(string status, int? exitCode, HealthState health, int? ageSeconds)
    {
        var parsed = StatusTextParser.Parse(status);

        Assert.Equal(exitCode, parsed.ExitCode);
        Assert.Equal(health, parsed.Health);
        Assert.Equal(ageSeconds, (int?)parsed.Age?.TotalSeconds);
    }
}
