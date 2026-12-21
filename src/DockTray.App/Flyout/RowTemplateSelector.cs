using DockTray.Presentation.Flyout;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DockTray.App.Flyout;

public sealed partial class RowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Section { get; set; }

    public DataTemplate? Project { get; set; }

    public DataTemplate? Container { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        SectionRowViewModel => Section,
        ProjectRowViewModel => Project,
        _ => Container,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
