using System.Globalization;
using Microsoft.Extensions.Logging;

namespace DockTray.Core.Diagnostics;

/// <summary>Prosty log do pliku z rotacją 5 × 1 MB. Bez kolejek i wątków w tle – aplikacja loguje rzadko.</summary>
public sealed class FileLogger(string directory, LogLevel minimumLevel, long maxFileSize = 1024 * 1024, int maxFiles = 5) : ILogger
{
    private const string FileName = "docktray.log";

    private readonly Lock _gate = new();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= minimumLevel && logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{ShortName(logLevel)}] {formatter(state, exception)}{(exception is null ? "" : Environment.NewLine + exception)}{Environment.NewLine}");

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, FileName);
                Rotate(path);
                File.AppendAllText(path, line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Pełny dysk albo plik otwarty w edytorze nie mogą wywrócić aplikacji.
            }
        }
    }

    private void Rotate(string path)
    {
        if (new FileInfo(path) is not { Exists: true } file || file.Length < maxFileSize)
        {
            return;
        }

        for (var i = maxFiles - 1; i >= 1; i--)
        {
            var source = i == 1 ? path : Numbered(i - 1);
            if (File.Exists(source))
            {
                File.Move(source, Numbered(i), overwrite: true);
            }
        }

        string Numbered(int index) => Path.Combine(directory, $"docktray.{index}.log");
    }

    private static string ShortName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        _ => "CRT",
    };
}
