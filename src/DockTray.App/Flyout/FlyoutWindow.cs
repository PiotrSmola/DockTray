using System.Numerics;
using DockTray.App.Platform;
using DockTray.Presentation.Flyout;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using WinRT.Interop;

namespace DockTray.App.Flyout;

/// <summary>Okno flyoutu: bez ramki i paska tytułu, akryl, zaokrąglone rogi, wysokość dopasowana do treści.</summary>
internal sealed partial class FlyoutWindow : Window
{
    private static readonly TimeSpan s_animationTime = TimeSpan.FromMilliseconds(150);

    private readonly FlyoutView _view;
    private readonly FlyoutSizer _sizer = new();
    private readonly FlyoutBackdrop _backdrop = new();
    private readonly HWND _handle;
    private FlyoutPlacement? _placement;
    private bool _isResizeQueued;

    public FlyoutWindow(FlyoutViewModel viewModel)
    {
        Title = "DockTray";
        _handle = new HWND(WindowNative.GetWindowHandle(this));
        _view = new FlyoutView(viewModel);
        _sizer.Children.Add(_view);
        _sizer.ContentHeightChanged += QueueResize;
        Content = _sizer;
        SystemBackdrop = _backdrop;
        ApplyTheme();

        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(true, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "DockTray.ico"));
    }

    public void ApplyTheme()
    {
        var isLight = SystemTheme.IsLight;
        _view.RequestedTheme = isLight ? ElementTheme.Light : ElementTheme.Dark;
        _backdrop.SetTheme(isLight);
    }

    /// <param name="placement">Miejsce przy ikonie.</param>
    /// <param name="onVisible">Wywoływane, gdy pierwsza klatka jest na ekranie.</param>
    public void ShowAt(FlyoutPlacement placement, Action onVisible)
    {
        _placement = placement;
        _sizer.MaxContentHeight = placement.MaxHeight;

        // Najpierw przeniesienie na właściwy monitor, żeby treść zmierzyła się w jego skali.
        Resize();
        _sizer.UpdateLayout();
        Resize();

        ApplyFrame();
        // Okno pokazane przed narysowaniem treści miga na czarno, więc do pierwszej klatki DWM go nie wyświetla.
        SetCloaked(true);
        AppWindow.Show();
        CompositionTarget.Rendered += OnFirstFrame;
        PInvoke.SetForegroundWindow(_handle);
        _view.FocusFirst();

        void OnFirstFrame(object? sender, RenderedEventArgs e)
        {
            CompositionTarget.Rendered -= OnFirstFrame;
            StartAnimation(placement.Edge);
            SetCloaked(false);

            // Okno otwarte skrótem jest aktywne, ale klawiatura zostaje przy ramce i treść nie dostaje nawet Esc.
            InputFocusController.GetForIsland(_view.XamlRoot.ContentIsland).TrySetFocus();
            onVisible();
        }
    }

    public void Hide() => AppWindow.Hide();

    public void Destroy()
    {
        _sizer.ContentHeightChanged -= QueueResize;
        _view.Detach();
        Close();
    }

    private void QueueResize()
    {
        // Zmiana rozmiaru okna w trakcie pomiaru wywołałaby układ rekurencyjnie.
        if (!_isResizeQueued)
        {
            _isResizeQueued = DispatcherQueue.TryEnqueue(() =>
            {
                _isResizeQueued = false;
                Resize();
            });
        }
    }

    private void Resize()
    {
        if (_placement is null)
        {
            return;
        }

        var bounds = _placement.GetBounds(FlyoutSizer.ContentWidth, _sizer.ContentHeight > 0 ? _sizer.ContentHeight : 400);

        // Okno ma ramkę systemową (cień i rogi), więc jest minimalnie większe od treści.
        var frameWidth = AppWindow.Size.Width - AppWindow.ClientSize.Width;
        var frameHeight = AppWindow.Size.Height - AppWindow.ClientSize.Height;
        bounds.X -= _placement.Edge == TaskbarEdge.Left ? 0 : frameWidth;
        bounds.Y -= _placement.Edge == TaskbarEdge.Top ? 0 : frameHeight;
        bounds.Width += frameWidth;
        bounds.Height += frameHeight;
        AppWindow.MoveAndResize(bounds);
    }

    private unsafe void ApplyFrame()
    {
        var corner = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        PInvoke.DwmSetWindowAttribute(_handle, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(DWM_WINDOW_CORNER_PREFERENCE));
    }

    private unsafe void SetCloaked(bool isCloaked)
    {
        BOOL value = isCloaked;
        PInvoke.DwmSetWindowAttribute(_handle, DWMWINDOWATTRIBUTE.DWMWA_CLOAK, &value, (uint)sizeof(BOOL));
    }

    private void StartAnimation(TaskbarEdge edge)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(_view, true);
        var visual = ElementCompositionPreview.GetElementVisual(_view);
        if (!new UISettings().AnimationsEnabled)
        {
            return;
        }

        var from = edge switch
        {
            TaskbarEdge.Top => new Vector3(0, -16, 0),
            TaskbarEdge.Left => new Vector3(-16, 0, 0),
            TaskbarEdge.Right => new Vector3(16, 0, 0),
            _ => new Vector3(0, 16, 0),
        };

        var compositor = visual.Compositor;
        var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0, 1));
        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0, from);
        slide.InsertKeyFrame(1, Vector3.Zero, easing);
        slide.Duration = s_animationTime;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, easing);
        fade.Duration = s_animationTime;
        visual.StartAnimation("Translation", slide);
        visual.StartAnimation(nameof(Visual.Opacity), fade);
    }
}
