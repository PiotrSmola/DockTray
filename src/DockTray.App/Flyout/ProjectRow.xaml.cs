using System.ComponentModel;
using DockTray.Presentation.Flyout;
using Microsoft.UI.Xaml.Controls;

namespace DockTray.App.Flyout;

public sealed partial class ProjectRow : UserControl
{
    private ProjectRowViewModel? _row;

    public ProjectRow()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    public ProjectRowViewModel? Row
    {
        get => _row;
        set
        {
            if (_row == value)
            {
                return;
            }

            Detach();
            _row = value;
            Bindings.Update();
            Attach();
        }
    }

    /// <summary>Kontrolki osiągalne strzałką w prawo z klawiatury.</summary>
    public IReadOnlyList<Control> FocusTargets => [ExpandButton, Switch];

    public MenuFlyout CreateMenu()
    {
        var menu = new MenuFlyout();
        if (_row is { HasFolder: true } row)
        {
            var item = new MenuFlyoutItem { Text = App.Texts.OpenProjectFolder, Icon = new FontIcon { Glyph = "\uE838" } };
            item.Click += (_, _) => row.OpenFolderCommand.Execute(null);
            menu.Items.Add(item);
        }

        return menu;
    }

    private void Attach()
    {
        if (_row is not null && IsLoaded)
        {
            _row.PropertyChanged -= OnRowChanged;
            _row.PropertyChanged += OnRowChanged;
            RowAutomation.Publish(this, _row.AutomationName);
        }
    }

    private void Detach()
    {
        if (_row is not null)
        {
            _row.PropertyChanged -= OnRowChanged;
        }
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RowViewModel.AutomationName))
        {
            RowAutomation.Publish(this, _row!.AutomationName);
        }
    }
}
