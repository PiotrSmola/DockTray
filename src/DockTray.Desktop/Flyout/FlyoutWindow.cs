using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using DockTray.Presentation.Flyout;

namespace DockTray.Desktop.Flyout;

/// <summary>Okno bez ramki przy pasku systemowym, o wysokości dopasowanej do treści.</summary>
internal sealed class FlyoutWindow : Window
{
    private const double FlyoutWidth = 360;
    private const double Gap = 12;

    private readonly FlyoutView _view;
    private readonly Border _frame;

    public FlyoutWindow(FlyoutViewModel viewModel)
    {
        Title = "DockTray";
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://DockTray/Assets/DockTray.png")));
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        Width = FlyoutWidth;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;

        _view = new FlyoutView(viewModel);
        _frame = new Border { Child = _view, BorderThickness = new Thickness(1), ClipToBounds = true };
        _frame[!Border.BackgroundProperty] = _frame.GetResourceObservable("DtFlyoutBrush").ToBinding();
        _frame[!Border.BorderBrushProperty] = _frame.GetResourceObservable("DtFlyoutStrokeBrush").ToBinding();
        Content = _frame;
        SizeChanged += (_, _) => PlaceNearTray();
    }

    public void Open()
    {
        PlaceNearTray();
        Show();
        PlaceNearTray();
        Activate();

        // Bez kompozytora (niektóre pulpity Linuksa) przezroczyste rogi byłyby czarne.
        _frame.CornerRadius = new CornerRadius(ActualTransparencyLevel == WindowTransparencyLevel.None ? 0 : 8);
        _view.FocusFirst();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled)
        {
            _view.HandleShortcut(e);
        }
    }

    /// <summary>
    /// System nie podaje położenia ikony, więc okno staje w prawym rogu od strony paska:
    /// na macOS i w GNOME pasek jest u góry, w KDE i Xfce zwykle na dole.
    /// </summary>
    private void PlaceNearTray()
    {
        if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is not { } screen)
        {
            return;
        }

        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        MaxHeight = Math.Min(720, (area.Height / scale) - (2 * Gap));

        var isPanelOnTop = OperatingSystem.IsMacOS() || area.Y > screen.Bounds.Y;
        var height = (int)(Bounds.Height * scale);
        Position = new PixelPoint(
            area.Right - (int)((FlyoutWidth + Gap) * scale),
            isPanelOnTop ? area.Y + (int)(Gap / 2 * scale) : area.Bottom - height - (int)(Gap * scale));
    }
}
