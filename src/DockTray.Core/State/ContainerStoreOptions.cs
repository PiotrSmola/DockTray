namespace DockTray.Core.State;

/// <summary>Odstępy czasu używane przez <see cref="ContainerStore"/>. Testy je skracają.</summary>
public sealed record ContainerStoreOptions
{
    /// <summary><c>docker compose up</c> wysyła serię zdarzeń – zbieramy je w jedną aktualizację.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(150);

    public TimeSpan OfflinePing { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan StartingPing { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Przerwy przed kolejnymi próbami po zerwaniu strumienia zdarzeń.</summary>
    public IReadOnlyList<TimeSpan> Backoff { get; init; } =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    /// <summary>Ile nieudanych prób po zerwaniu strumienia oznacza, że silnik nie działa.</summary>
    public int FailuresBeforeOffline { get; init; } = 2;

    /// <summary>Jak długo start projektu czeka, aż zależność będzie zdrowa.</summary>
    public TimeSpan DependencyTimeout { get; init; } = TimeSpan.FromSeconds(60);
}
