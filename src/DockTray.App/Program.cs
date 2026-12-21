using DockTray.App.Interop;
using DockTray.App.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace DockTray.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Instalator uruchamia aplikację ze specjalnymi argumentami; wtedy Run() kończy proces, zanim załaduje się WinUI.
        // Autostart i flyout przy pierwszym uruchomieniu nie potrzebują haka: to samo robi każdy zwykły start.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => Autostart.Set(false))
            .Run();

        // Mutex w przestrzeni sesji: każdy zalogowany użytkownik ma własną ikonę.
        using var singleInstance = new Mutex(initiallyOwned: true, @"Local\DockTray", out var isFirst);
        if (!isFirst && !WaitUntilOnlyInstance(singleInstance))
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

    /// <summary>
    /// Druga kopia otwiera okno pierwszej i kończy pracę (<c>false</c>). Pierwsza mogła jeszcze nie utworzyć okna
    /// albo właśnie się zamyka, więc próbujemy, aż odpowie lub zwolni mutex.
    /// </summary>
    private static bool WaitUntilOnlyInstance(Mutex singleInstance)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (MessageWindow.ActivateRunningInstance())
            {
                return false;
            }

            try
            {
                if (singleInstance.WaitOne(100))
                {
                    return true;
                }
            }
            catch (AbandonedMutexException)
            {
                return true;
            }
        }

        return false;
    }
}
