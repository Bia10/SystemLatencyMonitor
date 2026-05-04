using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SystemLatencyMonitor.UI.Views;

public partial class ProcessView : UserControl
{
    private static readonly AdaptiveDetailLayoutOptions HardFaultLayout = new(
        MinTableViewportWidth: 980D,
        MinDetailWidth: 360D,
        MaxDetailWidth: 760D,
        PreferredDetailRatio: 0.39D,
        ColumnSpacing: 10D,
        StackedRowSpacing: 8D
    );

    private static readonly AdaptiveDetailLayoutOptions SoftFaultLayout = new(
        MinTableViewportWidth: 760D,
        MinDetailWidth: 360D,
        MaxDetailWidth: 720D,
        PreferredDetailRatio: 0.41D,
        ColumnSpacing: 10D,
        StackedRowSpacing: 8D
    );

    private Grid? _hardFaultContentGrid;
    private Border? _hardFaultSelectedProcessPanel;
    private Grid? _softFaultContentGrid;
    private Border? _softFaultSelectedProcessPanel;

    public ProcessView()
    {
        InitializeComponent();

        _hardFaultContentGrid = this.FindControl<Grid>(nameof(HardFaultContentGrid));
        _hardFaultSelectedProcessPanel = this.FindControl<Border>(nameof(HardFaultSelectedProcessPanel));
        _softFaultContentGrid = this.FindControl<Grid>(nameof(SoftFaultContentGrid));
        _softFaultSelectedProcessPanel = this.FindControl<Border>(nameof(SoftFaultSelectedProcessPanel));

        HookAdaptivePanel(_hardFaultSelectedProcessPanel);
        HookAdaptivePanel(_softFaultSelectedProcessPanel);

        SizeChanged += (_, _) => UpdateAdaptiveLayout();
        AttachedToVisualTree += (_, _) => UpdateAdaptiveLayout();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void UpdateAdaptiveLayout()
    {
        if (_hardFaultContentGrid is not null && _hardFaultSelectedProcessPanel is not null)
        {
            AdaptiveDetailLayout.Apply(
                Bounds.Width,
                _hardFaultContentGrid,
                _hardFaultSelectedProcessPanel.IsVisible,
                HardFaultLayout,
                _hardFaultSelectedProcessPanel
            );
        }

        if (_softFaultContentGrid is not null && _softFaultSelectedProcessPanel is not null)
        {
            AdaptiveDetailLayout.Apply(
                Bounds.Width,
                _softFaultContentGrid,
                _softFaultSelectedProcessPanel.IsVisible,
                SoftFaultLayout,
                _softFaultSelectedProcessPanel
            );
        }
    }

    private void HookAdaptivePanel(Control? panel)
    {
        if (panel is null)
        {
            return;
        }

        panel.PropertyChanged += AdaptivePanelPropertyChanged;
    }

    private void AdaptivePanelPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            UpdateAdaptiveLayout();
        }
    }
}
