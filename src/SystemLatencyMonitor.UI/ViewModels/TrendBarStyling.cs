using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.UI.ViewModels;

internal static class TrendBarStyling
{
    public static TrendBarFill Classify(double sampleValue, double scale, TrendBarSeverityProfile profile)
    {
        if (sampleValue <= 0D)
        {
            return TrendBarFill.Idle;
        }

        return profile switch
        {
            TrendBarSeverityProfile.InterruptLatencyMicroseconds => ClassifyByThreshold(
                sampleValue,
                lowThreshold: InterruptThresholds.Warning250Us,
                mediumThreshold: InterruptThresholds.Warning1000Us,
                highThreshold: 2000D
            ),
            TrendBarSeverityProfile.InterruptExecutionMicroseconds => ClassifyByThreshold(
                sampleValue,
                lowThreshold: InterruptThresholds.Warning250Us,
                mediumThreshold: InterruptThresholds.Warning500Us,
                highThreshold: InterruptThresholds.Warning1000Us
            ),
            TrendBarSeverityProfile.InterruptWindowMilliseconds => ClassifyByThreshold(
                sampleValue,
                lowThreshold: 0.25D,
                mediumThreshold: 1D,
                highThreshold: 2D
            ),
            _ => ClassifyRelative(sampleValue, scale),
        };
    }

    public static TrendBarFill ClassifyCpuInterruptWindowUtilization(
        double windowMilliseconds,
        double windowDurationMilliseconds
    )
    {
        if (windowMilliseconds <= 0D || windowDurationMilliseconds <= 0D)
        {
            return TrendBarFill.Idle;
        }

        var utilizationPercent = windowMilliseconds / windowDurationMilliseconds * 100D;
        return ClassifyByThreshold(
            utilizationPercent,
            lowThreshold: InterruptThresholds.CpuWindowLowUtilizationPercent,
            mediumThreshold: InterruptThresholds.CpuWindowMediumUtilizationPercent,
            highThreshold: InterruptThresholds.CpuWindowHighUtilizationPercent
        );
    }

    private static TrendBarFill ClassifyRelative(double sampleValue, double scale)
    {
        if (scale <= 0D)
        {
            return TrendBarFill.Idle;
        }

        var ratio = sampleValue / scale;
        if (ratio >= 0.9D)
        {
            return TrendBarFill.Critical;
        }

        if (ratio >= 0.7D)
        {
            return TrendBarFill.High;
        }

        if (ratio >= 0.4D)
        {
            return TrendBarFill.Medium;
        }

        return TrendBarFill.Low;
    }

    private static TrendBarFill ClassifyByThreshold(
        double sampleValue,
        double lowThreshold,
        double mediumThreshold,
        double highThreshold
    )
    {
        if (sampleValue < lowThreshold)
        {
            return TrendBarFill.Low;
        }

        if (sampleValue < mediumThreshold)
        {
            return TrendBarFill.Medium;
        }

        if (sampleValue < highThreshold)
        {
            return TrendBarFill.High;
        }

        return TrendBarFill.Critical;
    }
}
