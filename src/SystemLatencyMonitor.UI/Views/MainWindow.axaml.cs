using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.UI.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnUiRefreshRatePressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.CycleUiRefreshRate();
            e.Handled = true;
        }
    }
}
