using System.Text.RegularExpressions;
using DockTray.Core.State;

namespace DockTray.Presentation.Localization;

/// <summary>Zamienia typowe błędy Dockera na zdanie dla człowieka. Nieznane zostawia bez zmian.</summary>
public static partial class DockerErrorText
{
    public static string Humanize(OperationFailure failure, Texts texts) => failure.Kind switch
    {
        FailureKind.NotResponding => texts.DockerNotResponding,
        FailureKind.DependencyFailed => Texts.Format(texts.DependencyFailed, failure.Message),
        _ => Humanize(failure.Message, texts),
    };

    public static string Humanize(string message, Texts texts)
    {
        if (message.Contains("port is already allocated", StringComparison.OrdinalIgnoreCase)
            || message.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
            || message.Contains("ports are not available", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase))
        {
            if (HostPortRegex().Match(message) is { Success: true } hostPort)
            {
                return Texts.Format(texts.PortInUse, hostPort.Groups[1].Value);
            }

            // Ostatni pasujący adres: przed nim bywa nazwa sieci albo adres kontenera.
            if (PortRegex().Matches(message) is { Count: > 0 } matches)
            {
                return Texts.Format(texts.PortInUse, matches[^1].Groups[1].Value);
            }
        }

        return message;
    }

    // Nowszy Docker: „failed to bind host port 0.0.0.0:8080/tcp” albo „…port for 0.0.0.0:8080:172.17.0.2:80/tcp”.
    [GeneratedRegex(@"host port (?:for )?(?:[\d.]+|\[[^\]]*\]):(\d{2,5})")]
    private static partial Regex HostPortRegex();

    [GeneratedRegex(@"(?:\d{1,3}(?:\.\d{1,3}){3}|\[?::\]?):(\d{2,5})\b(?!/)")]
    private static partial Regex PortRegex();
}
