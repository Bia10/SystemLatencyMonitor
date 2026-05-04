using System;
using Avalonia.Controls;
using Avalonia.Layout;

namespace SystemLatencyMonitor.UI.Views;

internal readonly record struct AdaptiveDetailLayoutOptions(
    double MinTableViewportWidth,
    double MinDetailWidth,
    double MaxDetailWidth,
    double PreferredDetailRatio,
    double ColumnSpacing,
    double StackedRowSpacing
);

internal static class AdaptiveDetailLayout
{
    public static void Apply(
        double availableWidth,
        Grid contentGrid,
        bool detailVisible,
        AdaptiveDetailLayoutOptions options,
        params Border[] panels
    )
    {
        var effectiveWidth = contentGrid.Bounds.Width > 0D ? contentGrid.Bounds.Width : availableWidth;
        var detailWidth = 0D;
        var useWideLayout = detailVisible && TryCalculateDetailWidth(effectiveWidth, options, out detailWidth);

        contentGrid.ColumnDefinitions = useWideLayout ? new ColumnDefinitions("*,Auto") : new ColumnDefinitions("*");
        contentGrid.RowDefinitions = useWideLayout ? new RowDefinitions("*") : new RowDefinitions("*,Auto");
        contentGrid.ColumnSpacing = useWideLayout ? options.ColumnSpacing : 0D;
        contentGrid.RowSpacing = useWideLayout ? 0D : options.StackedRowSpacing;

        foreach (var panel in panels)
        {
            Grid.SetColumn(panel, useWideLayout ? 1 : 0);
            Grid.SetRow(panel, useWideLayout ? 0 : 1);
            panel.Width = useWideLayout ? detailWidth : double.NaN;
            panel.MaxWidth = useWideLayout ? detailWidth : double.PositiveInfinity;
            panel.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.VerticalAlignment = VerticalAlignment.Stretch;
        }
    }

    private static bool TryCalculateDetailWidth(
        double availableWidth,
        AdaptiveDetailLayoutOptions options,
        out double detailWidth
    )
    {
        var usableWidth = Math.Max(0D, availableWidth - options.ColumnSpacing);
        var maxAllowedDetailWidth = usableWidth - options.MinTableViewportWidth;

        if (maxAllowedDetailWidth < options.MinDetailWidth)
        {
            detailWidth = 0D;
            return false;
        }

        var preferredWidth = usableWidth * options.PreferredDetailRatio;
        detailWidth = Math.Min(
            Math.Clamp(preferredWidth, options.MinDetailWidth, options.MaxDetailWidth),
            maxAllowedDetailWidth
        );
        return true;
    }
}
