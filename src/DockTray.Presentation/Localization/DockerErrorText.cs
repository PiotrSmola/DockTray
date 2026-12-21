using System.Text.RegularExpressions;

namespace DockTray.Presentation.Localization;

/// <summary>Zamienia typowe błędy Dockera na zdanie dla człowieka. Nieznane zostawia bez zmian.</summary>
public static partial class DockerErrorText
{
    public static string Humanize(string message, Texts texts)
    {
        if (message.Contains("port is already allocated", StringComparison.OrdinalIgnoreCase)
            || message.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
            || message.Contains("ports are not available", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase))
        {
            // Ostatni pasujący adres: przed nim bywa nazwa sieci albo adres kontenera.
            if (PortRegex().Matches(message) is { Count: > 0 } matches)
            {
                return Texts.Format(texts.PortInUse, matches[^1].Groups[1].Value);
            }
        }

        return message;
    }

    [GeneratedRegex(@"(?:\d{1,3}(?:\.\d{1,3}){3}|\[?::\]?):(\d{2,5})\b(?!/)")]
    private static partial Regex PortRegex();
}
