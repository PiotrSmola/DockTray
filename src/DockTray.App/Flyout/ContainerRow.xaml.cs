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
            case nameof(ContainerRowViewModel.HasActions) or nameof(ContainerRowViewModel.HasPort) or nameof(ContainerRowViewModel.CanOpenBrowser):
                UpdateActions();
                break;
        }
    }

    private void UpdateActions()
    {
        var showActions = (_isPointerOver || _isFocused) && _row?.HasActions == true;
        Actions.Visibility = showActions ? Visibility.Visible : Visibility.Collapsed;
        BrowserButton.Visibility = _row?.CanOpenBrowser == true ? Visibility.Visible : Visibility.Collapsed;
        PortChip.Visibility = !showActions && _row?.HasPort == true ? Visibility.Visible : Visibility.Collapsed;
    }
}
