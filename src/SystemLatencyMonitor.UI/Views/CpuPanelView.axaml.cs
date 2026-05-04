using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SystemLatencyMonitor.UI.Views;

public partial class CpuPanelView : UserControl
{
    private static readonly AdaptiveDetailLayoutOptions CpuSummaryLayout = new(
        MinTableViewportWidth: 720D,
        MinDetailWidth: 380D,
        MaxDetailWidth: 720D,
        PreferredDetailRatio: 0.43D,
        ColumnSpacing: 10D,
        StackedRowSpacing: 8D
    );

    private Grid? _cpuSelectionContentGrid;
    private Border? _selectedCpuSummaryPanel;

    public CpuPanelView()
    {
        InitializeComponent();

        _cpuSelectionContentGrid = this.FindControl<Grid>(nameof(CpuSelectionContentGrid));
        _selectedCpuSummaryPanel = this.FindControl<Border>(nameof(SelectedCpuSummaryPanel));

        HookAdaptivePanel(_selectedCpuSummaryPanel);

        SizeChanged += (_, _) => UpdateAdaptiveLayout();
        AttachedToVisualTree += (_, _) => UpdateAdaptiveLayout();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void UpdateAdaptiveLayout()
    {
        if (_cpuSelectionContentGrid is null || _selectedCpuSummaryPanel is null)
        {
            return;
        }

        AdaptiveDetailLayout.Apply(
            Bounds.Width,
            _cpuSelectionContentGrid,
            _selectedCpuSummaryPanel.IsVisible,
            CpuSummaryLayout,
            _selectedCpuSummaryPanel
        );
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
