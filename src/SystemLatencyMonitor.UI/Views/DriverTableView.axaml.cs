using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SystemLatencyMonitor.UI.Views;

public partial class DriverTableView : UserControl
{
    private static readonly AdaptiveDetailLayoutOptions DpcLayout = new(
        MinTableViewportWidth: 1120D,
        MinDetailWidth: 380D,
        MaxDetailWidth: 760D,
        PreferredDetailRatio: 0.37D,
        ColumnSpacing: 10D,
        StackedRowSpacing: 8D
    );

    private static readonly AdaptiveDetailLayoutOptions IsrLayout = new(
        MinTableViewportWidth: 1120D,
        MinDetailWidth: 380D,
        MaxDetailWidth: 760D,
        PreferredDetailRatio: 0.37D,
        ColumnSpacing: 10D,
        StackedRowSpacing: 8D
    );

    private static readonly AdaptiveDetailLayoutOptions LiveInterruptLayout = new(
        MinTableViewportWidth: 680D,
        MinDetailWidth: 360D,
        MaxDetailWidth: 620D,
        PreferredDetailRatio: 0.40D,
        ColumnSpacing: 10D,
        StackedRowSpacing: 10D
    );

    private Grid? _dpcContentGrid;
    private Border? _selectedDpcPanel;
    private Grid? _isrContentGrid;
    private Border? _selectedIsrPanel;
    private Grid? _liveInterruptsContentGrid;
    private Border? _selectedEventPanel;
    private Border? _emptyEventPanel;

    public DriverTableView()
    {
        InitializeComponent();

        _dpcContentGrid = this.FindControl<Grid>(nameof(DpcContentGrid));
        _selectedDpcPanel = this.FindControl<Border>(nameof(SelectedDpcPanel));
        _isrContentGrid = this.FindControl<Grid>(nameof(IsrContentGrid));
        _selectedIsrPanel = this.FindControl<Border>(nameof(SelectedIsrPanel));
        _liveInterruptsContentGrid = this.FindControl<Grid>(nameof(LiveInterruptsContentGrid));
        _selectedEventPanel = this.FindControl<Border>(nameof(SelectedEventPanel));
        _emptyEventPanel = this.FindControl<Border>(nameof(EmptyEventPanel));

        HookAdaptivePanel(_selectedDpcPanel);
        HookAdaptivePanel(_selectedIsrPanel);
        HookAdaptivePanel(_selectedEventPanel);
        HookAdaptivePanel(_emptyEventPanel);

        SizeChanged += (_, _) => UpdateAdaptiveLayout();
        AttachedToVisualTree += (_, _) => UpdateAdaptiveLayout();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void UpdateAdaptiveLayout()
    {
        if (_dpcContentGrid is not null && _selectedDpcPanel is not null)
        {
            AdaptiveDetailLayout.Apply(
                Bounds.Width,
                _dpcContentGrid,
                _selectedDpcPanel.IsVisible,
                DpcLayout,
                _selectedDpcPanel
            );
        }

        if (_isrContentGrid is not null && _selectedIsrPanel is not null)
        {
            AdaptiveDetailLayout.Apply(
                Bounds.Width,
                _isrContentGrid,
                _selectedIsrPanel.IsVisible,
                IsrLayout,
                _selectedIsrPanel
            );
        }

        if (_liveInterruptsContentGrid is null || _selectedEventPanel is null || _emptyEventPanel is null)
        {
            return;
        }

        AdaptiveDetailLayout.Apply(
            Bounds.Width,
            _liveInterruptsContentGrid,
            true,
            LiveInterruptLayout,
            _selectedEventPanel,
            _emptyEventPanel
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
