using System.Windows.Input;

namespace DockTray.Presentation.Flyout;

/// <summary>Co pokazuje środkowa część flyoutu.</summary>
public enum FlyoutPage
{
    /// <summary>Lista kontenerów (także ostatnio widzianych, gdy silnik nie działa).</summary>
    List,

    /// <summary>Ikona, tytuł, opis i przyciski: silnik wyłączony, brak kontenerów, brak dostępu itd.</summary>
    Message,

    /// <summary>Silnik startuje; widać kolejkę akcji i licznik czasu.</summary>
    Starting,
}

public sealed record MessagePage(string Title, string Text, string? PrimaryLabel = null, ICommand? PrimaryCommand = null, string? LinkLabel = null, ICommand? LinkCommand = null)
{
    public bool HasPrimary => PrimaryLabel is not null;

    public bool HasLink => LinkLabel is not null;
}

/// <summary>Pasek z błędem nad listą.</summary>
public sealed record FlyoutAlert(string Title, string Text);

/// <summary>Pytanie zasłaniające flyout przed operacją, której nie da się cofnąć.</summary>
public sealed record Confirmation(string Title, string Text, string ConfirmLabel, string CancelLabel, ICommand ConfirmCommand, ICommand CancelCommand);

public sealed record QueuedActionViewModel(string Title, string Details, string CancelLabel, ICommand CancelCommand);

public enum TrayCommand
{
    Separator,
    Open,
    StartEngine,
    StopEngine,
    ReleaseMemory,
    OpenDockerDesktop,
    Settings,
    Exit,
}

/// <param name="Hint">Skrót klawiszowy albo dopisek po prawej.</param>
/// <param name="IsDefault">Pogrubiona pozycja – to samo, co lewe kliknięcie.</param>
public sealed record TrayMenuItem(TrayCommand Command, string Label = "", string Hint = "", bool IsEnabled = true, bool IsDefault = false);
