using System.ComponentModel;
using DockTray.Core.Settings;
using DockTray.Presentation.Flyout;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace DockTray.App.Flyout;

public sealed partial class FlyoutView : UserControl
{
    public FlyoutView(FlyoutViewModel viewModel)
    {
        Vm = viewModel;
        InitializeComponent();

        // ItemsSource z kodu, bo po zmianie języka trzeba odtworzyć widoczne wiersze.
        RowList.ItemsSource = Vm.Rows;
        Vm.PropertyChanged += OnViewModelChanged;
        Vm.SearchFocusRequested += OnSearchFocusRequested;
    }

    public FlyoutViewModel Vm { get; }

    public static Visibility DesktopLinkVisibility(bool canOpen, bool hasLastKnown) =>
        canOpen && !hasLastKnown ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Okno jest niszczone po kilku minutach, a ViewModel żyje dalej.</summary>
    public void Detach()
    {
        Vm.PropertyChanged -= OnViewModelChanged;
        Vm.SearchFocusRequested -= OnSearchFocusRequested;
        Bindings.StopTracking();
        RowList.ItemsSource = null;
    }

    public void FocusFirst()
    {
        if (Vm.HasConfirmation)
        {
            CancelButton?.Focus(FocusState.Programmatic);
        }
        else if (Vm.IsListPage)
        {
            RowList.Focus(FocusState.Programmatic);
        }
        else if (Vm.IsMessagePage && PrimaryButton.Visibility == Visibility.Visible)
        {
            PrimaryButton.Focus(FocusState.Programmatic);
        }
        else
        {
            MoreButton.Focus(FocusState.Programmatic);
        }
    }

    protected override void OnPreviewKeyDown(KeyRoutedEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        if (e.Key == VirtualKey.Escape)
        {
            Vm.HandleEscape();
            e.Handled = true;
        }
        else if (Vm.Settings.IsCapturingHotkey)
        {
            CaptureHotkey(e.Key);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.F && IsDown(VirtualKey.Control))
        {
            Vm.FocusSearch();
            e.Handled = true;
        }
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void CaptureHotkey(VirtualKey key)
    {
        if (key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftWindows or VirtualKey.RightWindows
            or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftShift or VirtualKey.RightShift
            or VirtualKey.LeftMenu or VirtualKey.RightMenu)
        {
            // Sam modyfikator – czekamy na właściwy klawisz.
            return;
        }

        var modifiers = HotkeyModifiers.None;
        modifiers |= IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows) ? HotkeyModifiers.Win : 0;
        modifiers |= IsDown(VirtualKey.Control) ? HotkeyModifiers.Control : 0;
        modifiers |= IsDown(VirtualKey.Menu) ? HotkeyModifiers.Alt : 0;
        modifiers |= IsDown(VirtualKey.Shift) ? HotkeyModifiers.Shift : 0;

        var name = key switch
        {
            >= VirtualKey.A and <= VirtualKey.Z or >= VirtualKey.Number0 and <= VirtualKey.Number9 => ((char)key).ToString(),
            >= VirtualKey.F1 and <= VirtualKey.F24 => $"F{key - VirtualKey.F1 + 1}",
            _ => null,
        };
        Vm.Settings.OnHotkeyPressed(name is null ? null : HotkeyGesture.Parse(new HotkeyGesture(modifiers, name).ToString()));
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FlyoutViewModel.T))
        {
            RowList.ItemsSource = null;
            RowList.ItemsSource = Vm.Rows;
        }
        else if (e.PropertyName == nameof(FlyoutViewModel.IsSettingsOpen) && !Vm.IsSettingsOpen && Vm.IsOpen)
        {
            SettingsButton.Focus(FocusState.Programmatic);
        }
    }

    private void OnSearchFocusRequested() => SearchBox.Focus(FocusState.Keyboard);

    // ---------- Lista ----------

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        // Tytuł sekcji to nie wiersz: strzałki i mysz mają go omijać.
        var isRow = args.Item is not SectionRowViewModel;
        args.ItemContainer.IsHitTestVisible = isRow;
        args.ItemContainer.IsTabStop = isRow;
        args.ItemContainer.IsEnabled = isRow;
    }

    private void OnListGotFocus(object sender, RoutedEventArgs e) => FindContainerRow(e.OriginalSource)?.SetFocused(true);

    private void OnListLostFocus(object sender, RoutedEventArgs e)
    {
        if (FindContainerRow(e.OriginalSource) is { } row)
        {
            var focused = FocusManager.GetFocusedElement(XamlRoot);
            if (FindContainerRow(focused) != row)
            {
                row.SetFocused(false);
            }
        }
    }

    private void OnRowContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        var item = RowAutomation.FindItem(args.OriginalSource as DependencyObject);
        var menu = item?.ContentTemplateRoot switch
        {
            ContainerRow container => container.CreateMenu(),
            ProjectRow project => project.CreateMenu(),
            _ => null,
        };

        if (item is null || menu is null or { Items.Count: 0 })
        {
            return;
        }

        args.Handled = true;
        var hasPoint = args.TryGetPosition(item, out Point point);
        menu.ShowAt(item, hasPoint ? point : new Point(item.ActualWidth / 2, item.ActualHeight / 2));
    }

    /// <summary>Spacja przełącza, Enter rozwija projekt, strzałki w bok przechodzą po przyciskach wiersza.</summary>
    private void OnListPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var item = RowAutomation.FindItem(e.OriginalSource as DependencyObject);
        if (item is null)
        {
            return;
        }

        var isItemFocused = ReferenceEquals(e.OriginalSource, item);
        switch (e.Key)
        {
            case VirtualKey.Space when isItemFocused:
                (item.ContentTemplateRoot switch
                {
                    ContainerRow container => container.Row?.ToggleCommand,
                    ProjectRow project => project.Row?.ToggleCommand,
                    _ => null,
                })?.Execute(null);
                e.Handled = true;
                break;

            case VirtualKey.Enter when isItemFocused && item.ContentTemplateRoot is ProjectRow project:
                project.Row?.ToggleExpandedCommand.Execute(null);
                e.Handled = true;
                break;

            case VirtualKey.Left or VirtualKey.Right:
                MoveInsideRow(item, e.Key == VirtualKey.Right ? 1 : -1);
                e.Handled = true;
                break;
        }
    }

    private void MoveInsideRow(ListViewItem item, int direction)
    {
        var targets = (item.ContentTemplateRoot switch
        {
            ContainerRow container => container.FocusTargets,
            ProjectRow project => project.FocusTargets,
            _ => [],
        }).Where(c => c.Visibility == Visibility.Visible && c.ActualWidth > 0).ToList();

        var current = targets.FindIndex(c => c.FocusState != FocusState.Unfocused) + direction;
        if (current < 0)
        {
            item.Focus(FocusState.Keyboard);
        }
        else if (current < targets.Count)
        {
            targets[current].Focus(FocusState.Keyboard);
        }
    }

    private static ContainerRow? FindContainerRow(object? element) =>
        RowAutomation.FindItem(element as DependencyObject)?.ContentTemplateRoot as ContainerRow;

    // ---------- Przyciski ----------

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (var entry in Vm.EngineMenu)
        {
            var item = new MenuFlyoutItem { Text = entry.Label, IsEnabled = entry.IsEnabled, KeyboardAcceleratorTextOverride = entry.Hint };
            item.Click += (_, _) => Vm.Execute(entry.Command);
            menu.Items.Add(item);
        }

        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
        }

        var settings = new MenuFlyoutItem { Text = Vm.T.Settings };
        settings.Click += (_, _) => Vm.OpenSettingsCommand.Execute(null);
        menu.Items.Add(settings);
        var exit = new MenuFlyoutItem { Text = Vm.T.Quit };
        exit.Click += (_, _) => Vm.Execute(TrayCommand.Exit);
        menu.Items.Add(exit);
        menu.ShowAt(MoreButton);
    }

    private void OnAlertCloseClick(InfoBar sender, object args) => Vm.DismissAlertCommand.Execute(null);

    private void OnPrimaryClick(object sender, RoutedEventArgs e) => Vm.Message?.PrimaryCommand?.Execute(null);

    private void OnLinkClick(object sender, RoutedEventArgs e) => Vm.Message?.LinkCommand?.Execute(null);

    private void OnUpdateClick(object sender, RoutedEventArgs e) => Vm.ApplyUpdateCommand.Execute(null);

    private void OnLastKnownClick(object sender, RoutedEventArgs e) => Vm.ToggleLastKnownCommand.Execute(null);

    private void OnDockerDesktopClick(object sender, RoutedEventArgs e) => Vm.OpenDockerDesktopCommand.Execute(null);

    private void OnSettingsClick(object sender, RoutedEventArgs e) => Vm.OpenSettingsCommand.Execute(null);

    private void OnSettingsBack(object? sender, EventArgs e) => Vm.CloseSettingsCommand.Execute(null);

    private void OnSettingsLoaded(object sender, RoutedEventArgs e) => SettingsPage.FocusFirst();

    private void OnConfirmationLoaded(object sender, RoutedEventArgs e) => CancelButton.Focus(FocusState.Programmatic);

    private void OnConfirmClick(object sender, RoutedEventArgs e) => Vm.Confirmation?.ConfirmCommand.Execute(null);

    private void OnCancelClick(object sender, RoutedEventArgs e) => Vm.Confirmation?.CancelCommand.Execute(null);
}
