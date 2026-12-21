using DockTray.Core.Settings;

namespace DockTray.Presentation.Platform;

/// <summary>Wszystko, co aplikacja robi inaczej na każdym systemie.</summary>
public interface IPlatformServices
{
    /// <summary>Wykonuje akcję na wątku interfejsu.</summary>
    void Post(Action action);

    void OpenUrl(string url);

    void OpenFolder(string path);

    /// <summary>Otwiera terminal z <c>docker logs -f</c>.</summary>
    void ShowLogs(string containerName);

    void CopyText(string text);

    void Notify(string title, string text);

    void SetAutostart(bool enabled);

    bool SupportsGlobalHotkey { get; }

    /// <summary>Rejestruje skrót w miejsce poprzedniego. <c>false</c> = zajęty przez inny program.</summary>
    bool RegisterHotkey(HotkeyGesture gesture);

    void ShowFlyout();

    void HideFlyout();

    void Exit();
}
