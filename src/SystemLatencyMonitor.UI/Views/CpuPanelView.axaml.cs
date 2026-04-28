using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SystemLatencyMonitor.UI.Views;

public partial class CpuPanelView : UserControl
{
    public CpuPanelView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
