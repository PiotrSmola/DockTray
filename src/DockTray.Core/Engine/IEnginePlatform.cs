namespace DockTray.Core.Engine;

/// <summary>Różnice między systemami w uruchamianiu i zatrzymywaniu silnika.</summary>
public interface IEnginePlatform
{
    /// <summary>Czy jest Docker Desktop, którego okno można otworzyć.</summary>
    bool HasDockerDesktop { get; }

    /// <summary>Czy potrafimy uruchomić i zatrzymać silnik.</summary>
    bool CanControlEngine { get; }

    /// <summary>Czy „Zwolnij RAM” ma sens (WSL, czyli tylko Windows).</summary>
    bool CanReleaseMemory { get; }

    /// <summary>Zleca start silnika i wraca, nie czekając, aż zacznie odpowiadać.</summary>
    Task<bool> StartEngineAsync(CancellationToken cancellationToken);

    Task<bool> StopEngineAsync(CancellationToken cancellationToken);

    Task<bool> ReleaseMemoryAsync(CancellationToken cancellationToken);

    bool OpenDockerDesktop();
}
