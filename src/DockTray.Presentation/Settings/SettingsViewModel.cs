using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DockTray.Core.Settings;
using DockTray.Presentation.Localization;
using DockTray.Presentation.Platform;
using DockTray.Presentation.Updates;

namespace DockTray.Presentation.Settings;

/// <summary>Pozycja listy wyboru. <c>ToString</c> daje etykietę także kontrolkom, które nie używają szablonu.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record HiddenContainerViewModel(string Key, string UnhideLabel, IRelayCommand UnhideCommand);

/// <summary>Strona ustawień. Każda zmiana zapisuje się od razu, bez przycisku „Zapisz”.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    public const string RepositoryUrl = "https://github.com/PiotrSmola/DockTray";

    private static readonly int[] StopTimeouts = [1, 5, 10, 30, 60, 120];

    private readonly SettingsStore _store;
    private readonly UpdateCoordinator _updates;
    private readonly IPlatformServices _platform;

    public SettingsViewModel(SettingsStore store, UpdateCoordinator updates, IPlatformServices platform)
    {
        _store = store;
        _updates = updates;
        _platform = platform;
        T = Texts.For(store.Current.Language);
        Refresh();
    }

    [ObservableProperty]
    public partial Texts T { get; private set; }

    public ObservableCollection<HiddenContainerViewModel> Hidden { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Choice<string?>> Languages { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Choice<int>> StopTimeoutChoices { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> HotkeyParts { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HotkeyButtonText))]
    public partial bool IsCapturingHotkey { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHotkeyError))]
    public partial string HotkeyError { get; private set; } = "";

    [ObservableProperty]
    public partial string UpdateTitle { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdateHint))]
    public partial string UpdateHint { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanCheckForUpdates { get; private set; }

    public bool HasHotkeyError => HotkeyError.Length > 0;

    public bool HasUpdateHint => UpdateHint.Length > 0;

    public string HotkeyButtonText => IsCapturingHotkey ? T.Cancel : T.Change;

    public bool HasHidden => Hidden.Count > 0;

    public bool SupportsHotkey => _platform.SupportsGlobalHotkey;

    public string AutostartLabel => OperatingSystem.IsWindows() ? T.AutostartWindows : T.AutostartOther;

    public string VersionText => "DockTray " + _updates.CurrentVersion;

    public bool Autostart
    {
        get => _store.Current.Autostart;
        set
        {
            if (value != Autostart)
            {
                _store.Update(s => s with { Autostart = value });
                _platform.SetAutostart(value);
            }
        }
    }

    public bool StartEngineOnLaunch
    {
        get => _store.Current.StartEngineOnLaunch;
        set => _store.Update(s => s with { StartEngineOnLaunch = value });
    }

    public bool ShowStopped
    {
        get => _store.Current.ShowStopped;
        set => _store.Update(s => s with { ShowStopped = value });
    }

    public bool NotifyOnCrash
    {
        get => _store.Current.NotifyOnCrash;
        set => _store.Update(s => s with { NotifyOnCrash = value });
    }

    public bool CheckForUpdates
    {
        get => _store.Current.CheckForUpdates;
        set => _store.Update(s => s with { CheckForUpdates = value });
    }

    public bool BetaUpdates
    {
        get => _store.Current.BetaUpdates;
        set => _store.Update(s => s with { BetaUpdates = value });
    }

    // Listy wyboru w obu interfejsach potrafią na chwilę ustawić null przy podmianie pozycji – wtedy nic nie zmieniamy.
    public Choice<string?>? SelectedLanguage
    {
        get => Languages.FirstOrDefault(l => l.Value == _store.Current.Language);
        set
        {
            if (value is not null && value.Value != _store.Current.Language)
            {
                _store.Update(s => s with { Language = value.Value });
            }
        }
    }

    public Choice<int>? SelectedStopTimeout
    {
        get => StopTimeoutChoices.FirstOrDefault(t => t.Value == _store.Current.StopTimeoutSeconds);
        set
        {
            if (value is not null && value.Value != _store.Current.StopTimeoutSeconds)
            {
                _store.Update(s => s with { StopTimeoutSeconds = value.Value });
            }
        }
    }

    public void Refresh()
    {
        var settings = _store.Current;
        var languageChanged = Texts.For(settings.Language) != T;
        T = Texts.For(settings.Language);

        if (languageChanged || Languages.Count == 0)
        {
            Languages = [new(null, T.LanguageSystem), new("pl", "Polski"), new("en", "English")];
        }

        if (StopTimeoutChoices.All(c => c.Value != settings.StopTimeoutSeconds))
        {
            // Wartość wpisana ręcznie do pliku też ma być widoczna na liście.
            StopTimeoutChoices = [.. StopTimeouts.Append(settings.StopTimeoutSeconds).Distinct().Order().Select(s => new Choice<int>(s, $"{s} s"))];
        }

        if (languageChanged || !settings.Hidden.SequenceEqual(Hidden.Select(h => h.Key)))
        {
            Hidden.Clear();
            foreach (var key in settings.Hidden)
            {
                Hidden.Add(new HiddenContainerViewModel(key, T.Unhide, new RelayCommand(() =>
                    _store.Update(s => s with { Hidden = [.. s.Hidden.Where(k => k != key)] }))));
            }
        }

        if (string.Join('+', HotkeyParts) != settings.Hotkey)
        {
            HotkeyParts = HotkeyGesture.Parse(settings.Hotkey)?.Parts ?? [];
        }

        (UpdateTitle, CanCheckForUpdates) = !_updates.IsSupported
            ? (T.UpdatesUnsupported, false)
            : _updates.State switch
            {
                UpdateState.Checking => (T.Checking, false),
                UpdateState.UpToDate => (T.UpToDate, true),
                UpdateState.Ready => (Texts.Format(T.UpdateReady, _updates.ReadyVersion), true),
                UpdateState.Failed => (T.UpdateFailed, true),
                _ => (settings.LastUpdateCheck is null ? T.UpdateNotChecked : T.UpToDate, true),
            };
        UpdateHint = settings.LastUpdateCheck is { } checkedAt
            ? Texts.Format(T.LastChecked, checkedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
            : "";

        // Reszta właściwości czyta wprost z ustawień, więc wystarczy ogłosić zmianę wszystkich.
        OnPropertyChanged(string.Empty);
    }

    public void OnClosed()
    {
        IsCapturingHotkey = false;
        HotkeyError = "";
    }

    public void CancelHotkeyCapture() => IsCapturingHotkey = false;

    public void ReportHotkeyTaken() => HotkeyError = T.HotkeyTaken;

    /// <summary>Kombinacja wciśnięta w trakcie zmiany skrótu; <c>null</c> = nieobsługiwany klawisz.</summary>
    public void OnHotkeyPressed(HotkeyGesture? gesture)
    {
        if (!IsCapturingHotkey)
        {
            return;
        }

        if (gesture is null)
        {
            HotkeyError = T.HotkeyInvalid;
            return;
        }

        if (!_platform.RegisterHotkey(gesture))
        {
            HotkeyError = T.HotkeyTaken;

            // Nieudana rejestracja zwolniła poprzedni skrót, więc trzeba go przywrócić.
            if (HotkeyGesture.Parse(_store.Current.Hotkey) is { } previous)
            {
                _platform.RegisterHotkey(previous);
            }

            return;
        }

        IsCapturingHotkey = false;
        HotkeyError = "";
        _store.Update(s => s with { Hotkey = gesture.ToString() });
    }

    [RelayCommand]
    private void ChangeHotkey()
    {
        HotkeyError = "";
        IsCapturingHotkey = !IsCapturingHotkey;
    }

    [RelayCommand]
    private void CheckNow() => _ = _updates.CheckAsync();

    [RelayCommand]
    private void OpenRepository()
    {
        _platform.HideFlyout();
        _platform.OpenUrl(RepositoryUrl);
    }
}
