using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using DockTray.Presentation.Flyout;

namespace DockTray.Desktop.Controls;

/// <summary>Konwertery stanu ViewModeli na właściwości kontrolek.</summary>
public static class Convert
{
    public static FuncValueConverter<SwitchState, bool?> ToChecked { get; } = new(s => s switch
    {
        SwitchState.On => true,
        SwitchState.Off => false,
        _ => null,
    });

    public static FuncValueConverter<bool, double> ToChevronAngle { get; } = new(isExpanded => isExpanded ? 90 : 0);

    public static FuncValueConverter<bool, Thickness> ToRowPadding { get; } = new(isNested => isNested ? new Thickness(38, 7, 12, 7) : new Thickness(12, 8));

    public static FuncValueConverter<bool, FontWeight> ToNameWeight { get; } = new(isNested => isNested ? FontWeight.Normal : FontWeight.SemiBold);

    /// <summary>Do klas stylu: <c>Classes.running="{Binding Dot, Converter=…, ConverterParameter=Running}"</c>.</summary>
    public static FuncValueConverter<DotKind, string, bool> IsDot { get; } = new((kind, name) => kind.ToString() == name);
}
