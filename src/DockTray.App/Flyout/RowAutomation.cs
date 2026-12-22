using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DockTray.App.Flyout;

/// <summary>
/// Czytnik ekranu czyta nazwę <see cref="ListViewItem"/>, a dane wiersza zna tylko jego zawartość.
/// Ta klasa przenosi nazwę z zawartości na element listy.
/// </summary>
internal static class RowAutomation
{
    public static void Publish(FrameworkElement content, string? name)
    {
        if (FindItem(content) is { } item)
        {
            AutomationProperties.SetName(item, name ?? "");
        }
    }

    public static ListViewItem? FindItem(DependencyObject? element)
    {
        while (element is not null and not ListViewItem)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return element as ListViewItem;
    }
}
