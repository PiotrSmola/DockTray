using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DockTray.Core.Engine;

public sealed record ProcessResult(bool Started, int ExitCode, string Output)
{
    public bool Success => Started && ExitCode == 0;
}

public interface IProcessRunner
{
    /// <summary>Uruchamia program bez okna i czeka na koniec. Nie rzuca wyjątku, gdy programu nie ma.</summary>
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Uruchamia program i nie czeka na niego.</summary>
    bool Launch(string fileName, IReadOnlyList<string> arguments);
}

public sealed class ProcessRunner(ILogger logger) : IProcessRunner
{
    // Program potomny, który został w tle, trzyma wyjście otwarte jeszcze po zakończeniu polecenia.
    private static readonly TimeSpan s_outputGrace = TimeSpan.FromSeconds(1);

    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = CreateStartInfo(fileName, arguments, redirect: true) };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            logger.LogInformation("Nie udało się uruchomić {FileName}: {Message}", fileName, ex.Message);
            return new ProcessResult(false, -1, ex.Message);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            Task all = Task.WhenAll(output, error);
            await all.WaitAsync(s_outputGrace, limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var text = all.IsCompletedSuccessfully ? (output.Result + error.Result).Trim() : "";
            logger.LogInformation("{FileName} {Arguments} → kod {ExitCode}. {Output}", fileName, string.Join(' ', arguments), process.ExitCode, text);
            return new ProcessResult(true, process.ExitCode, text);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("{FileName} {Arguments} nie zakończył się w {Timeout}.", fileName, string.Join(' ', arguments), timeout);
            return new ProcessResult(true, -1, "timeout");
        }
    }

    public bool Launch(string fileName, IReadOnlyList<string> arguments)
    {
        try
        {
            using var process = Process.Start(CreateStartInfo(fileName, arguments, redirect: false));
            return process is not null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            logger.LogWarning("Nie udało się uruchomić {FileName}: {Message}", fileName, ex.Message);
            return false;
        }
    }

    private static ProcessStartInfo CreateStartInfo(string fileName, IReadOnlyList<string> arguments, bool redirect)
    {
        var info = new ProcessStartInfo(fileName)
        {
            CreateNoWindow = redirect,
            UseShellExecute = false,
            RedirectStandardOutput = redirect,
            RedirectStandardError = redirect,
        };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or AggregateException)
        {
            // Proces zdążył się zakończyć.
        }
    }
}
