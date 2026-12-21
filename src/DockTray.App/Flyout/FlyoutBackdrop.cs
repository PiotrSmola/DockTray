using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace DockTray.App.Flyout;

/// <summary>
/// Akryl, który zawsze zachowuje się jak w aktywnym oknie. Gotowy DesktopAcrylicBackdrop przy każdym otwarciu
/// zaczyna od jednolitego koloru i dopiero po aktywacji okna przechodzi w akryl, co widać jako mignięcie.
/// </summary>
internal sealed partial class FlyoutBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _configuration;
    private SystemBackdropTheme _theme;

    public void SetTheme(bool isLight)
    {
        _theme = isLight ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark;
        if (_configuration is not null)
        {
            _configuration.Theme = _theme;
        }
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        _configuration = new SystemBackdropConfiguration { IsInputActive = true, Theme = _theme };
        _controller = new DesktopAcrylicController();
        _controller.AddSystemBackdropTarget(connectedTarget);
        _controller.SetSystemBackdropConfiguration(_configuration);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
        _configuration = null;
    }

    /// <summary>
    /// Motyw ustawiamy sami w <see cref="SetTheme"/>. Wersja bazowa rzuca wyjątek przy zmianie motywu systemu,
    /// gdy okno nie korzysta z domyślnej konfiguracji.
    /// </summary>
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
    }
}
