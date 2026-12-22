using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DockTray.Presentation.Flyout;

namespace DockTray.Desktop.Flyout;

public sealed partial class FlyoutView : UserControl
{
    public FlyoutView() => InitializeComponent();

    public FlyoutView(FlyoutViewModel viewModel)
        : this()
    {
        DataContext = viewModel;

        RowList.ContainerPrepared += (_, e) =>
        {
            // Tytuł sekcji to nie wiersz: strzałki i mysz mają go omijać.
            e.Container.IsEnabled = ViewModel.Rows[e.Index] is not SectionRowViewModel;
        };
        RowList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        RowList.AddHandler(ContextRequestedEvent, OnRowContextRequested, RoutingStrategies.Bubble);
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.SearchFocusRequested += () => Dispatcher.UIThread.Post(() => SearchBox.Focus());
    }

    private FlyoutViewModel ViewModel => (FlyoutViewModel)DataContext!;

    public void FocusFirst()
    {
        if (ViewModel.HasConfirmation)
        {
            CancelButton.Focus();
        }
        else if (ViewModel.IsListPage && FirstRow() is { } row)
        {
            row.Focus();
        }
        else if (ViewModel is { IsMessagePage: true, Message.HasPrimary: true })
        {
            PrimaryButton.Focus();
        }
        else
        {
            MoreButton.Focus();
        }
    }

    /// <summary>Skróty całego okna. Wywołuje je okno, bo gdy przycisk z fokusem się wyłączy, klawisze nie trafiają do tego widoku.</summary>
    public void HandleShortcut(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ViewModel.HandleEscape();
            e.Handled = true;
        }
        else if (e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            ViewModel.FocusSearch();
            e.Handled = true;
        }
    }

    private Control? FirstRow() => Enumerable.Range(0, ViewModel.Rows.Count).Select(RowList.ContainerFromIndex).FirstOrDefault(c => c is { IsEnabled: true });

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(FlyoutViewModel.IsSettingsOpen) when ViewModel.IsOpen:
                Dispatcher.UIThread.Post(() =>
                {
                    if (ViewModel.IsSettingsOpen)
                    {
                        SettingsPage.FocusFirst();
                    }
                    else
                    {
                        SettingsButton.Focus();
                    }
                });
                break;
            case nameof(FlyoutViewModel.HasConfirmation) when ViewModel.HasConfirmation:
                Dispatcher.UIThread.Post(() => CancelButton.Focus());
                break;
        }
    }

    /// <summary>Spacja przełącza, Enter rozwija projekt. Pozostałe akcje są w menu wiersza (Shift+F10).</summary>
    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not ListBoxItem { DataContext: RowViewModel row })
        {
            return;
        }

        var command = (e.Key, row) switch
        {
            (Key.Space, ContainerRowViewModel container) => container.ToggleCommand,
            (Key.Space, ProjectRowViewModel project) => project.ToggleCommand,
            (Key.Enter, ProjectRowViewModel project) => project.ToggleExpandedCommand,
            _ => null,
        };
        if (command is not null)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnRowContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if ((e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: RowViewModel row } item)
        {
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.Pointer };
        foreach (var entry in RowMenu.For(row, ViewModel.T))
        {
            if (entry.StartsGroup)
            {
                menu.Items.Add(new Separator());
            }

            menu.Items.Add(new MenuItem { Header = entry.Label, Command = entry.Command });
        }

        if (menu.Items.Count > 0)
        {
            menu.ShowAt(item, showAtPointer: e.TryGetPosition(item, out _));
            e.Handled = true;
        }
    }

    private void OnMoreClick(object? sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var entry in ViewModel.EngineMenu)
        {
            Add(entry.Label, entry.Command, entry.IsEnabled);
        }

        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        Add(ViewModel.T.Settings, TrayCommand.Settings, true);
        Add(ViewModel.T.Quit, TrayCommand.Exit, true);
        menu.ShowAt(MoreButton);

        void Add(string label, TrayCommand command, bool isEnabled)
        {
            var item = new MenuItem { Header = label, IsEnabled = isEnabled };
            item.Click += (_, _) => ViewModel.Execute(command);
            menu.Items.Add(item);
        }
    }

    private void OnSettingsBack(object? sender, EventArgs e) => ViewModel.CloseSettingsCommand.Execute(null);
}
