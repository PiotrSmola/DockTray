using System.ComponentModel;
using DockTray.Presentation.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DockTray.App.Settings;

public sealed partial class SettingsView : UserControl
{
    private bool _isUpdatingLists;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (Vm is not null)
            {
                Vm.PropertyChanged += OnViewModelChanged;
                RefreshLists();
            }
        };
        Unloaded += (_, _) =>
        {
            if (Vm is not null)
            {
                Vm.PropertyChanged -= OnViewModelChanged;
            }
        };
    }

    public event EventHandler? BackRequested;

    public SettingsViewModel? Vm
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    private Style KeyStyle => (Style)Resources["KeyStyle"];

    public void FocusFirst() => BackButton.Focus(FocusState.Programmatic);

    private void OnBackClick(object sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(SettingsViewModel.HotkeyParts))
        {
            RefreshLists();
        }
    }

    private void RefreshLists()
    {
        if (Vm is null)
        {
            return;
        }

        _isUpdatingLists = true;
        Fill(LanguageBox, Vm.Languages.Select(l => l.Label), Vm.Languages.ToList().IndexOf(Vm.SelectedLanguage!));
        Fill(StopTimeoutBox, Vm.StopTimeoutChoices.Select(t => t.Label), Vm.StopTimeoutChoices.ToList().IndexOf(Vm.SelectedStopTimeout!));
        _isUpdatingLists = false;

        HotkeyKeys.Children.Clear();
        foreach (var part in Vm.HotkeyParts)
        {
            HotkeyKeys.Children.Add(new ContentControl { Content = part, Style = KeyStyle, IsTabStop = false });
        }
    }

    private static void Fill(ComboBox box, IEnumerable<string> labels, int selected)
    {
        var wanted = labels.ToList();
        if (!box.Items.Cast<string>().SequenceEqual(wanted))
        {
            box.Items.Clear();
            foreach (var label in wanted)
            {
                box.Items.Add(label);
            }
        }

        box.SelectedIndex = selected;
    }

    private void OnLanguageBoxChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdatingLists && Vm is not null && LanguageBox.SelectedIndex >= 0)
        {
            Vm.SelectedLanguage = Vm.Languages[LanguageBox.SelectedIndex];
        }
    }

    private void OnStopTimeoutBoxChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdatingLists && Vm is not null && StopTimeoutBox.SelectedIndex >= 0)
        {
            Vm.SelectedStopTimeout = Vm.StopTimeoutChoices[StopTimeoutBox.SelectedIndex];
        }
    }
}
