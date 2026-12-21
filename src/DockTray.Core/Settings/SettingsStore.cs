using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace DockTray.Core.Settings;

/// <summary>Trzyma bieżące ustawienia i zapisuje je atomowo po każdej zmianie.</summary>
public sealed class SettingsStore
{
    private readonly string _path;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();
    private AppSettings _current;

    public SettingsStore(string path, ILogger logger)
    {
        _path = path;
        _logger = logger;
        _current = Load(out var exists);
        IsFirstRun = !exists;
    }

    public event Action<AppSettings>? Changed;

    /// <summary>Czy przy starcie nie było pliku ustawień.</summary>
    public bool IsFirstRun { get; }

    public AppSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        AppSettings updated;
        lock (_gate)
        {
            updated = change(_current).Normalize();
            if (updated == _current)
            {
                return;
            }

            _current = updated;
            Save(updated);
        }

        Changed?.Invoke(updated);
    }

    private AppSettings Load(out bool exists)
    {
        exists = File.Exists(_path);
        if (!exists)
        {
            return new AppSettings();
        }

        try
        {
            using var stream = File.OpenRead(_path);
            return (JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.AppSettings) ?? new AppSettings()).Normalize();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Nie udało się wczytać ustawień – używam domyślnych.");
            BackupBrokenFile();
            return new AppSettings();
        }
    }

    // Uszkodzony plik zostaje pod inną nazwą, żeby następny zapis nie skasował przypiętych kontenerów na zawsze.
    private void BackupBrokenFile()
    {
        try
        {
            File.Copy(_path, _path + ".bak", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Nie udało się zachować kopii ustawień: {Message}", ex.Message);
        }
    }

    private void Save(AppSettings settings)
    {
        var temporary = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, settings, SettingsJsonContext.Default.AppSettings);
                stream.Flush(flushToDisk: true);
            }

            // Podmiana pliku jest atomowa: przerwany zapis nigdy nie zostawi połowy JSON-a.
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Nie udało się zapisać ustawień.");
        }
    }
}
