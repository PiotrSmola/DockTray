namespace DockTray.Presentation.Updates;

public interface IUpdateService
{
    string CurrentVersion { get; }

    /// <summary>Aktualizacje działają tylko w zainstalowanej aplikacji, nie w kopii z folderu publikacji.</summary>
    bool IsSupported { get; }

    /// <summary>Szuka nowej wersji i pobiera ją. Zwraca numer pobranej wersji albo <c>null</c>, gdy nie ma nowszej.</summary>
    Task<string?> CheckAndDownloadAsync(bool includeBeta, CancellationToken cancellationToken);

    /// <summary>Instaluje pobraną wersję i uruchamia aplikację od nowa.</summary>
    void ApplyAndRestart();
}
