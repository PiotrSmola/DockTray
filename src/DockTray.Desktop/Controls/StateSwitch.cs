using Avalonia.Controls.Primitives;

namespace DockTray.Desktop.Controls;

/// <summary>Przełącznik pokazujący stan z Dockera. Kliknięcie wywołuje <c>Command</c>, ale samo niczego nie przestawia.</summary>
public sealed class StateSwitch : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    protected override void Toggle()
    {
    }
}
