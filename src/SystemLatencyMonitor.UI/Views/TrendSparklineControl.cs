using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.UI.Views;

public sealed class TrendSparklineControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<TrendBarViewModel>?> BarsProperty = AvaloniaProperty.Register<
        TrendSparklineControl,
        IReadOnlyList<TrendBarViewModel>?
    >(nameof(Bars));

    private static readonly IBrush EmptyBrush = SolidBrush("#1A2430");
    private static readonly IBrush IdleBrush = SolidBrush("#233142");
    private static readonly IBrush LowBrush = SolidBrush("#2DD4BF");
    private static readonly IBrush MediumBrush = SolidBrush("#FACC15");
    private static readonly IBrush HighBrush = SolidBrush("#F97316");
    private static readonly IBrush CriticalBrush = SolidBrush("#EF4444");
    private static readonly IPen LatestOutlinePen = new Pen(SolidBrush("#E6EDF3"), 1D);

    static TrendSparklineControl()
    {
        AffectsRender<TrendSparklineControl>(BarsProperty);
    }

    public TrendSparklineControl()
    {
        ClipToBounds = true;
    }

    public IReadOnlyList<TrendBarViewModel>? Bars
    {
        get => GetValue(BarsProperty);
        set => SetValue(BarsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var bars = Bars;
        if (bars is null || bars.Count == 0 || Bounds.Width <= 0D || Bounds.Height <= 0D)
        {
            return;
        }

        var slotWidth = Bounds.Width / bars.Count;
        var gap = slotWidth >= 3D ? Math.Min(2D, slotWidth * 0.2D) : 0D;
        var barWidth = Math.Max(1D, slotWidth - gap);
        var availableHeight = Math.Max(1D, Bounds.Height - 2D);

        for (var index = 0; index < bars.Count; index++)
        {
            var bar = bars[index];
            var ratio = Math.Clamp(bar.HeightRatio, 0D, 1D);
            var barHeight = Math.Max(2D, ratio * availableHeight);
            var x = (index * slotWidth) + (gap / 2D);
            var y = Bounds.Height - barHeight;
            var rect = new Rect(x, y, barWidth, barHeight);
            context.FillRectangle(ResolveBrush(bar.Fill), rect);
            if (bar.IsLatest)
            {
                context.DrawRectangle(null, LatestOutlinePen, rect);
            }
        }
    }

    private static IBrush ResolveBrush(TrendBarFill fill) =>
        fill switch
        {
            TrendBarFill.Empty => EmptyBrush,
            TrendBarFill.Idle => IdleBrush,
            TrendBarFill.Low => LowBrush,
            TrendBarFill.Medium => MediumBrush,
            TrendBarFill.High => HighBrush,
            TrendBarFill.Critical => CriticalBrush,
            _ => EmptyBrush,
        };

    private static IBrush SolidBrush(string color) => new SolidColorBrush(Color.Parse(color));
}
