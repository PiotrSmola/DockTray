using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace DockTray.App.Platform;

/// <summary>
/// Oddaje systemowi pamięć po zniszczonym oknie. Bezczynny program niczego nie alokuje, więc odśmiecanie samo by nie ruszyło,
/// a obiekty okna trzymałyby pamięć WinUI bez końca.
/// </summary>
internal static partial class MemoryTrimmer
{
    private const int HeapOptimizeResources = 3;

    /// <summary>Wywoływać z wątku interfejsu.</summary>
    public static void Trim(DispatcherQueue ui)
    {
        var before = PrivateMegabytes();
        GC.Collect();

        // Finalizatory zwalniają obiekty WinUI na wątku interfejsu, więc nie można tu na nie czekać. Stąd drugi krok po chwili.
        var timer = ui.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(2);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            var information = new HeapOptimizeResourcesInformation { Version = 1 };
            HeapSetInformation(0, HeapOptimizeResources, ref information, (nuint)Marshal.SizeOf<HeapOptimizeResourcesInformation>());
            App.Log($"Okno zwolnione: pamięć {before:0.0} → {PrivateMegabytes():0.0} MB, w tym .NET {GC.GetGCMemoryInfo().TotalCommittedBytes / 1024d / 1024d:0.0} MB.");
        };
        timer.Start();
    }

    private static double PrivateMegabytes()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64 / 1024d / 1024d;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool HeapSetInformation(nint heap, int informationClass, ref HeapOptimizeResourcesInformation information, nuint length);

    private struct HeapOptimizeResourcesInformation
    {
        public uint Version;
        public uint Flags;
    }
}
