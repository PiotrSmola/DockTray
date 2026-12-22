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
        else if (Vm.IsListPage && FirstRow() is { } row)
        {
            row.Focus(FocusState.Programmatic);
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
        else if (Vm.IsOpen && e.PropertyName is nameof(FlyoutViewModel.IsSettingsOpen) or nameof(FlyoutViewModel.Page) or nameof(FlyoutViewModel.HasConfirmation))
        {
            // Zniknął element z fokusem, a bez fokusu nie działa klawiatura, łącznie z Esc.
            // Odkładamy na później, bo nowa strona nie jest jeszcze widoczna.
            var focusSettingsButton = e.PropertyName == nameof(FlyoutViewModel.IsSettingsOpen);
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (!Vm.IsOpen || Vm.IsSettingsOpen)
                {
                    return;
                }

                if (focusSettingsButton)
                {
                    SettingsButton.Focus(FocusState.Programmatic);
                }
                else if (SearchBox.FocusState == FocusState.Unfocused)
                {
                    FocusFirst();
                }
            });
        }
    }

    private Control? FirstRow()
    {
        for (var i = 0; i < Vm.Rows.Count; i++)
        {
            if (Vm.Rows[i] is not SectionRowViewModel)
            {
                return RowList.ContainerFromIndex(i) as Control;
            }
        }

        return null;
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

    private void OnListGotFocus(object sender, RoutedEventArgs e)
    {
        // Przyciski pokazujemy tylko przy obsłudze klawiaturą; po otwarciu myszą fokus też stoi na pierwszym wierszu.
        if (e.OriginalSource is Control { FocusState: FocusState.Keyboard } control)
        {
            FindContainerRow(control)?.SetFocused(true);
        }
    }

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
        if (item?.Content is not RowViewModel row || RowMenu.For(row, Vm.T) is not { Count: > 0 } entries)
        {
            return;
        }

        args.Handled = true;
        var hasPoint = args.TryGetPosition(item, out Point point);
        CreateMenu(entries).ShowAt(item, hasPoint ? point : new Point(item.ActualWidth / 2, item.ActualHeight / 2));
    }

    private static MenuFlyout CreateMenu(IReadOnlyList<RowMenuItem> entries)
    {
        var menu = new MenuFlyout();
        foreach (var entry in entries)
        {
            if (entry.StartsGroup)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
            }

            var glyph = entry.Icon switch
            {
                RowMenuIcon.Pin => "\uE718",
                RowMenuIcon.Hide => "\uED1A",
                RowMenuIcon.Restart => "\uE72C",
                RowMenuIcon.Browser => "\uE774",
                RowMenuIcon.Logs => "\uE756",
                RowMenuIcon.Folder => "\uE838",
                _ => "\uE8C8",
            };
            var item = new MenuFlyoutItem { Text = entry.Label, Icon = new FontIcon { Glyph = glyph } };
            item.Click += (_, _) => entry.Command.Execute(null);
            menu.Items.Add(item);
        }

        return menu;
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
