namespace SystemLatencyMonitor.UI.ViewModels;

internal static class TrendScaling
{
    private const int RobustScaleMinimumPositiveSamples = 24;
    private const int RobustScaleTailPercentilePopulation = 144;
    private const double RobustScaleHeadroom = 1.15D;
    private const double RobustScaleOutlierActivationRatio = 1.8D;

    public static double ComputeRobustAutoScale(
        ReadOnlySpan<double> sorted,
        int visibleHistoryCount,
        int positiveHistoryCount,
        double peak,
        double fallbackScale
    )
    {
        if (peak <= 0D)
        {
            return fallbackScale;
        }

        if (positiveHistoryCount < RobustScaleMinimumPositiveSamples)
        {
            return peak;
        }

        var positiveValues = sorted.Slice(visibleHistoryCount - positiveHistoryCount, positiveHistoryCount);
        var q1 = ComputePercentile(positiveValues, positiveHistoryCount, 0.25D);
        var q3 = ComputePercentile(positiveValues, positiveHistoryCount, 0.75D);
        var robustTail = ComputePercentile(
            positiveValues,
            positiveHistoryCount,
            positiveHistoryCount >= RobustScaleTailPercentilePopulation ? 0.99D : 0.95D
        );
        var interquartileRange = Math.Max(0D, q3 - q1);
        var upperFence = q3 + (1.5D * interquartileRange);
        var candidateScale = Math.Max(Math.Max(robustTail, upperFence), q3) * RobustScaleHeadroom;
        candidateScale = Math.Min(candidateScale, peak);

        if (candidateScale <= 0D)
        {
            return peak;
        }

        if (peak <= candidateScale * RobustScaleOutlierActivationRatio)
        {
            return peak;
        }

        return candidateScale;
    }

    public static double ComputePercentile(ReadOnlySpan<double> sorted, int visibleHistoryCount, double percentile)
    {
        var percentileIndex = Math.Clamp(
            (int)Math.Ceiling(visibleHistoryCount * percentile) - 1,
            0,
            visibleHistoryCount - 1
        );
        return sorted[percentileIndex];
    }
}
