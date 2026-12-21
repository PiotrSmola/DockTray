using System.Text.Json.Serialization;

namespace DockTray.Core.Settings;

/// <summary>Kontener zapamiętany z ostatniego działania silnika, żeby dało się go włączyć przy wyłączonym Dockerze.</summary>
public sealed record KnownContainer(string Key, string Name, string Image, string? Project, string? WorkingDir);

/// <summary>Zawartość <c>settings.json</c>. Brakujące pola w starszych plikach dostają wartości domyślne.</summary>
/// <remarks>
/// Właściwości mają <c>set</c>, a nie <c>init</c>: generator System.Text.Json dla <c>init</c> nadpisuje brakujące pola
/// wartością <c>default</c>. Traktujemy ten typ jak niemutowalny i zmieniamy przez <c>with</c>.
/// </remarks>
public sealed record AppSettings
{
    public const string DefaultHotkey = "Win+Shift+D";
    public const int DefaultStopTimeout = 10;
    public const int MaxStopTimeout = 300;

    /// <summary>Uruchamiaj razem z systemem.</summary>
    public bool Autostart { get; set; } = true;

    /// <summary>Uruchamiaj Docker razem z DockTray.</summary>
    public bool StartEngineOnLaunch { get; set; }

    public bool ShowStopped { get; set; } = true;

    public string Hotkey { get; set; } = DefaultHotkey;

    public bool NotifyOnCrash { get; set; } = true;

    public int StopTimeoutSeconds { get; set; } = DefaultStopTimeout;

    /// <summary><c>null</c> = język systemu, w przeciwnym razie <c>pl</c> albo <c>en</c>.</summary>
    public string? Language { get; set; }

    public bool CheckForUpdates { get; set; } = true;

    public bool BetaUpdates { get; set; }

    public DateTimeOffset? LastUpdateCheck { get; set; }

    /// <summary>Klucze przypiętych kontenerów w kolejności przypinania.</summary>
    public IReadOnlyList<string> Pinned { get; set; } = [];

    public IReadOnlyList<string> Hidden { get; set; } = [];

    /// <summary>Zwinięte projekty Compose; nowe projekty są domyślnie rozwinięte.</summary>
    public IReadOnlyList<string> CollapsedProjects { get; set; } = [];

    public IReadOnlyList<KnownContainer> LastKnown { get; set; } = [];

    /// <summary>Naprawia wartości, których plik nie powinien zawierać (np. po ręcznej edycji).</summary>
    public AppSettings Normalize() => this with
    {
        Hotkey = Hotkey ?? DefaultHotkey,
        StopTimeoutSeconds = Math.Clamp(StopTimeoutSeconds, 0, MaxStopTimeout),
        Language = Language is "pl" or "en" ? Language : null,
        Pinned = Pinned ?? [],
        Hidden = Hidden ?? [],
        CollapsedProjects = CollapsedProjects ?? [],
        LastKnown = LastKnown ?? [],
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
public sealed partial class SettingsJsonContext : JsonSerializerContext;
