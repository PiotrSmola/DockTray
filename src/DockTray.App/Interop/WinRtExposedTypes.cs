using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DockTray.Presentation.Flyout;
using DockTray.Presentation.Settings;
using WinRT;

// Typy z projektów bez WinUI, które trafiają do kontrolek jako ItemsSource albo Command.
// Pod Native AOT ich tabele metod COM muszą powstać przy kompilacji, a generator widzi tylko ten projekt.
[assembly: GeneratedWinRTExposedExternalType(typeof(ObservableCollection<RowViewModel>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(ObservableCollection<QueuedActionViewModel>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(ObservableCollection<HiddenContainerViewModel>))]
[assembly: GeneratedWinRTExposedExternalType(typeof(RelayCommand))]
