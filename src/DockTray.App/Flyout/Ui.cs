using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Windows.UI.Text;

namespace DockTray.App.Flyout;

/// <summary>Funkcje przeliczające stan ViewModeli na właściwości kontrolek, używane w x:Bind.</summary>
internal static class Ui
{
    public static Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Ukrywa kontrolkę, ale zostawia jej fokus. Zwinięta oddałaby go przypadkowej kontrolce.</summary>
    public static double HiddenWhen(bool value) => value ? 0 : 1;

    public static double ChevronAngle(bool isExpanded) => isExpanded ? 90 : 0;

    public static Thickness RowPadding(bool isNested) => isNested ? new Thickness(34, 7, 8, 7) : new Thickness(8, 8, 8, 8);

    public static FontWeight NameWeight(bool isNested) => isNested ? FontWeights.Normal : FontWeights.SemiBold;
}
