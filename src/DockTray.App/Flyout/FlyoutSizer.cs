using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace DockTray.App.Flyout;

/// <summary>
/// Mierzy zawartość niezależnie od bieżącej wysokości okna, żeby okno mogło się do niej dopasować.
/// Górny limit wysokości zostawia wirtualizację listy włączoną.
/// </summary>
internal sealed partial class FlyoutSizer : Panel
{
    public const double ContentWidth = 360;

    private double _maxHeight = 600;

    public event Action? ContentHeightChanged;

    public double ContentHeight { get; private set; }

    public double MaxContentHeight
    {
        get => _maxHeight;
        set
        {
            if (_maxHeight != value)
            {
                _maxHeight = value;
                InvalidateMeasure();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = 0.0;
        foreach (var child in Children)
        {
            child.Measure(new Size(ContentWidth, _maxHeight));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        if (Math.Abs(height - ContentHeight) > 0.5)
        {
            ContentHeight = height;
            ContentHeightChanged?.Invoke();
        }

        return new Size(ContentWidth, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(new Rect(0, 0, ContentWidth, ContentHeight));
        }

        return finalSize;
    }
}
