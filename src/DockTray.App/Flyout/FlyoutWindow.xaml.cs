using Microsoft.UI.Xaml;

namespace DockTray.App.Flyout;

public sealed partial class FlyoutWindow : Window
{
    public FlyoutWindow() => InitializeComponent();

    public string Status { get; } = "Szkielet aplikacji działa.";
}
