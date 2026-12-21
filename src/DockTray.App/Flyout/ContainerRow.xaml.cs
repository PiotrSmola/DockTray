using System.ComponentModel;
using DockTray.Presentation.Flyout;
using DockTray.Presentation.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DockTray.App.Flyout;

public sealed partial class ContainerRow : UserControl
{
    private ContainerRowViewModel? _row;
    private bool _isPointerOver;
    private bool _isFocused;

    public ContainerRow()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    /// <summary>Lista używa tych samych kontrolek dla kolejnych wierszy, więc wartość się zmienia.</summary>
    public ContainerRowViewModel? Row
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
            _isPointerOver = false;
            _isFocused = false;
            Bindings.Update();
            Attach();
        }
    }

    /// <summary>Kontrolki osiągalne strzałką w prawo z klawiatury.</summary>
    public IReadOnlyList<Control> FocusTargets => [RestartButton, BrowserButton, LogsButton, Switch];

    private static Texts T => App.Texts;

    public void SetFocused(bool isFocused)
    {
        _isFocused = isFocused;
        UpdateActions();
    }

    public MenuFlyout CreateMenu()
    {
        var menu = new MenuFlyout();
        if (_row is not { } row)
        {
            return menu;
        }

        Add(row.PinLabel, "\uE718", row.TogglePinCommand);
        Add(T.Hide, "\uED1A", row.HideCommand);
        if (row.IsLive)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add(T.Restart, "\uE72C", row.RestartCommand);
            if (row.CanOpenBrowser)
            {
                Add(T.OpenInBrowser, "\uE774", row.OpenBrowserCommand);
            }

            Add(T.ShowLogs, "\uE756", row.ShowLogsCommand);
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        if (row.IsLive)
        {
            Add(T.CopyId, "\uE8C8", row.CopyIdCommand);
        }

        Add(T.CopyName, "\uE8C8", row.CopyNameCommand);
        if (row.HasFolder)
        {
            Add(T.OpenProjectFolder, "\uE838", row.OpenFolderCommand);
        }

        return menu;

        void Add(string text, string glyph, System.Windows.Input.ICommand command)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += (_, _) => command.Execute(null);
            menu.Items.Add(item);
        }
    }

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        _isPointerOver = true;
        UpdateActions();
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerOver = false;
        UpdateActions();
    }

    private void Attach()
    {
        if (_row is null || !IsLoaded)
        {
            return;
        }

        _row.PropertyChanged -= OnRowChanged;
        _row.PropertyChanged += OnRowChanged;
        SetLabel(RestartButton, T.Restart);
        SetLabel(BrowserButton, T.OpenInBrowser);
        SetLabel(LogsButton, T.ShowLogs);
        RowAutomation.Publish(this, _row.AutomationName);
        UpdateActions();

        static void SetLabel(Button button, string text)
        {
            AutomationProperties.SetName(button, text);
            ToolTipService.SetToolTip(button, text);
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
        switch (e.PropertyName)
        {
            case nameof(ContainerRowViewModel.AutomationName):
                RowAutomation.Publish(this, _row!.AutomationName);
                break;
            case nameof(ContainerRowViewModel.IsLive) or nameof(ContainerRowViewModel.IsBusy) or nameof(ContainerRowViewModel.HasPort) or nameof(ContainerRowViewModel.CanOpenBrowser):
                UpdateActions();
                break;
        }
    }

    private void UpdateActions()
    {
        var showActions = (_isPointerOver || _isFocused) && _row is { IsLive: true, IsBusy: false };
        Actions.Visibility = showActions ? Visibility.Visible : Visibility.Collapsed;
        BrowserButton.Visibility = _row?.CanOpenBrowser == true ? Visibility.Visible : Visibility.Collapsed;
        PortChip.Visibility = !showActions && _row?.HasPort == true ? Visibility.Visible : Visibility.Collapsed;
    }
}
