using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SystemLatencyMonitor.UI.Views;

public partial class ProcessView : UserControl
{
    public ProcessView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
