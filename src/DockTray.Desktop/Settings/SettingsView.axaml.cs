using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DockTray.Desktop.Settings;

public sealed partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    public event EventHandler? BackRequested;

    public void FocusFirst() => BackButton.Focus();

    private void OnBackClick(object? sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
}
