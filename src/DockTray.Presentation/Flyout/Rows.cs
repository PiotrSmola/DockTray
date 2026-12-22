using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DockTray.Core.State;

namespace DockTray.Presentation.Flyout;

/// <summary>Kolor kropki stanu. Obok zawsze jest tekst – kolor nie może być jedynym sygnałem.</summary>
public enum DotKind
{
    Off,
    Hollow,
    Running,
    Warning,
    Error,
}

public enum SwitchState
{
    Off,
    Mixed,
    On,
}

/// <summary>Wiersz listy we flyoucie. Lista jest płaska, żeby działała wirtualizacja i nawigacja strzałkami.</summary>
public abstract partial class RowViewModel(string key) : ObservableObject
{
    /// <summary>Stały identyfikator wiersza, po którym aktualizacja znajduje istniejący wiersz.</summary>
    public string Key { get; } = key;

    /// <summary>Opis dla czytnika ekranu.</summary>
    [ObservableProperty]
    public partial string AutomationName { get; set; } = "";
}

public sealed partial class SectionRowViewModel(string key) : RowViewModel(key)
{
    [ObservableProperty]
    public partial string Title { get; set; } = "";
}

public sealed partial class ProjectRowViewModel(string name, IRowActions actions) : RowViewModel("project:" + name)
{
    public string Name { get; } = name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolder))]
    public partial string? Folder { get; set; }

    [ObservableProperty]
    public partial string CountText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPartial))]
    public partial SwitchState Switch { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial string ExpandLabel { get; set; } = "";

    public bool IsPartial => Switch == SwitchState.Mixed;

    public bool HasFolder => !string.IsNullOrEmpty(Folder);

    [RelayCommand]
    private void Toggle() => actions.ToggleProject(this);

    [RelayCommand]
    private void ToggleExpanded() => actions.ToggleExpanded(Name);

    [RelayCommand]
    private void OpenFolder() => actions.OpenFolder(Folder);
}

public sealed partial class ContainerRowViewModel(string key, IRowActions actions) : RowViewModel(key)
{
    /// <summary>Kontener, którego dotyczy wiersz; <c>null</c>, gdy silnik nie działa i znamy tylko klucz.</summary>
    public ContainerInfo? Container { get; internal set; }

    /// <summary>Klucz przypięcia i kolejki: <c>projekt/usługa</c> albo nazwa.</summary>
    public string ContainerKey { get; internal set; } = "";

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Subtitle { get; set; } = "";

    [ObservableProperty]
    public partial bool IsError { get; set; }

    [ObservableProperty]
    public partial DotKind Dot { get; set; }

    /// <summary>Wiersz wewnątrz projektu Compose – z wcięciem i zwykłą grubością tekstu.</summary>
    [ObservableProperty]
    public partial bool IsNested { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPort))]
    public partial string PortText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActions))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenBrowser))]
    public partial string? BrowserUrl { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolder))]
    public partial string? Folder { get; set; }

    [ObservableProperty]
    public partial bool IsPinned { get; set; }

    [ObservableProperty]
    public partial string PinLabel { get; set; } = "";

    /// <summary>Silnik działa, więc restart, logi i kopiowanie ID mają sens.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActions))]
    public partial bool IsLive { get; set; }

    /// <summary>Czy po najechaniu pokazać restart, przeglądarkę i logi.</summary>
    public bool HasActions => IsLive && !IsBusy;

    public SwitchState Switch => IsOn ? SwitchState.On : SwitchState.Off;

    public bool HasPort => PortText.Length > 0;

    public bool CanOpenBrowser => BrowserUrl is not null;

    public bool HasFolder => !string.IsNullOrEmpty(Folder);

    partial void OnIsOnChanged(bool value) => OnPropertyChanged(nameof(Switch));

    [RelayCommand]
    private void Toggle() => actions.ToggleContainer(this);

    [RelayCommand]
    private void Restart() => actions.Restart(this);

    [RelayCommand]
    private void OpenBrowser() => actions.OpenUrl(BrowserUrl);

    [RelayCommand]
    private void ShowLogs() => actions.ShowLogs(this);

    [RelayCommand]
    private void TogglePin() => actions.TogglePin(this);

    [RelayCommand]
    private void Hide() => actions.Hide(this);

    [RelayCommand]
    private void CopyId() => actions.Copy(Container?.Id);

    [RelayCommand]
    private void CopyName() => actions.Copy(Container?.Name ?? ContainerKey);

    [RelayCommand]
    private void OpenFolder() => actions.OpenFolder(Folder);
}

/// <summary>Akcje wierszy wykonywane przez <see cref="FlyoutViewModel"/>.</summary>
public interface IRowActions
{
    void ToggleContainer(ContainerRowViewModel row);

    void ToggleProject(ProjectRowViewModel row);

    void ToggleExpanded(string projectName);

    void Restart(ContainerRowViewModel row);

    void ShowLogs(ContainerRowViewModel row);

    void TogglePin(ContainerRowViewModel row);

    void Hide(ContainerRowViewModel row);

    void OpenUrl(string? url);

    void OpenFolder(string? path);

    void Copy(string? text);
}
