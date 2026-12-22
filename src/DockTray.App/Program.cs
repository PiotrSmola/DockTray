using DockTray.App.Interop;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DockTray.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Mutex w przestrzeni sesji: każdy zalogowany użytkownik ma własną ikonę.
        using var singleInstance = new Mutex(initiallyOwned: true, @"Local\DockTray", out var isFirst);
        if (!isFirst && MessageWindow.ActivateRunningInstance())
        {
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }
}
