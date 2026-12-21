using System.Windows.Input;
using DockTray.Presentation.Flyout;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace DockTray.App.Controls;

/// <summary>
/// Przełącznik, który pokazuje stan z Dockera, a kliknięcie tylko wywołuje akcję.
/// Zwykły ToggleSwitch przestawiłby się sam i nie ma stanu pośredniego.
/// </summary>
public sealed partial class StateSwitch : ToggleButton
{
    public SwitchState State
    {
        get => IsChecked switch { true => SwitchState.On, false => SwitchState.Off, _ => SwitchState.Mixed };
        set => IsChecked = value switch { SwitchState.On => true, SwitchState.Off => false, _ => null };
    }

    public ICommand? Action { get; set; }

    /// <summary>Wspólna droga dla myszy, klawiatury i czytnika ekranu.</summary>
    protected override void OnToggle() => Action?.Execute(null);
}
