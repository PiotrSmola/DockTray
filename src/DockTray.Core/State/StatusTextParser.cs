using System.Globalization;
using System.Text.RegularExpressions;

namespace DockTray.Core.State;

/// <summary>Dane odczytane z tekstu <c>Status</c> z listy kontenerów, np. „Up 2 hours (healthy)”.</summary>
/// <param name="Age">Przybliżony czas od startu (działające) albo zakończenia (zatrzymane).</param>
public sealed record ParsedStatus(int? ExitCode, HealthState Health, TimeSpan? Age);

/// <summary>
/// Lista kontenerów nie podaje kodu wyjścia ani dat, tylko gotowy tekst po angielsku. Rozbieramy go,
/// żeby pokazać stan po polsku bez osobnego zapytania o każdy kontener.
/// </summary>
public static partial class StatusTextParser
{
    public static ParsedStatus Parse(string? status)
    {
        if (string.IsNullOrEmpty(status))
        {
            return new ParsedStatus(null, HealthState.None, null);
        }

        int? exitCode = null;
        if (ExitCodeRegex().Match(status) is { Success: true } exit
            && int.TryParse(exit.Groups[1].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var code))
        {
            exitCode = code;
        }

        var health = HealthState.None;
        if (status.Contains("(healthy)", StringComparison.Ordinal))
        {
            health = HealthState.Healthy;
        }
        else if (status.Contains("(unhealthy)", StringComparison.Ordinal))
        {
            health = HealthState.Unhealthy;
        }
        else if (status.Contains("(health: starting)", StringComparison.Ordinal))
        {
            health = HealthState.Starting;
        }

        return new ParsedStatus(exitCode, health, ParseAge(status));
    }

    private static TimeSpan? ParseAge(string status)
    {
        if (status.Contains("Less than a second", StringComparison.Ordinal))
        {
            return TimeSpan.Zero;
        }

        if (status.Contains("About a minute", StringComparison.Ordinal))
        {
            return TimeSpan.FromMinutes(1);
        }

        if (status.Contains("About an hour", StringComparison.Ordinal))
        {
            return TimeSpan.FromHours(1);
        }

        var match = AgeRegex().Match(status);
        if (!match.Success || !int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        return match.Groups[2].Value switch
        {
            "second" => TimeSpan.FromSeconds(value),
            "minute" => TimeSpan.FromMinutes(value),
            "hour" => TimeSpan.FromHours(value),
            "day" => TimeSpan.FromDays(value),
            "week" => TimeSpan.FromDays(value * 7),
            "month" => TimeSpan.FromDays(value * 30),
            "year" => TimeSpan.FromDays(value * 365),
            _ => null,
        };
    }

    [GeneratedRegex(@"^(?:Exited|Restarting) \((-?\d+)\)")]
    private static partial Regex ExitCodeRegex();

    [GeneratedRegex(@"(\d+) (second|minute|hour|day|week|month|year)s?\b")]
    private static partial Regex AgeRegex();
}
