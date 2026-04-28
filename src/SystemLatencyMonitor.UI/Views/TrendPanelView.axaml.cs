using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.UI.Views;

public partial class TrendPanelView : UserControl
{
    public TrendPanelView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnWindowBudgetPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MetricTrendViewModel viewModel)
        {
            viewModel.CycleWindowBudget();
            e.Handled = true;
        }
    }
}
