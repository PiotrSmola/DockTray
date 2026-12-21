using DockTray.Presentation.Flyout;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DockTray.App.Controls;

/// <summary>Kropka stanu w kolorze z bieżącego motywu.</summary>
public sealed partial class StatusDot : UserControl
{
    private DotKind _kind;

    public StatusDot() => InitializeComponent();

    public DotKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            VisualStateManager.GoToState(this, value.ToString(), useTransitions: false);
        }
    }
}
