using DockTray.App.Flyout;
using Microsoft.UI.Xaml;

namespace DockTray.App;

public sealed partial class App : Application
{
    private FlyoutWindow? _window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new FlyoutWindow();
        _window.Activate();
    }
}
