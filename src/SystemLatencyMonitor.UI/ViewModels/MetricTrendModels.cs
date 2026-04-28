namespace SystemLatencyMonitor.UI.ViewModels;

internal readonly record struct MetricTrendSnapshot(
    int ConfigurationVersion,
    string Caption,
    string DetailText,
    string CurrentValueText,
    string MinimumValueText,
    string MeanValueText,
    string MedianValueText,
    string StandardDeviationValueText,
    string Percentile95ValueText,
    string Percentile99ValueText,
    string PeakValueText,
    string ScaleText,
    string SampleCountText,
    string WindowBudgetText,
    PooledTrendBars BarsLease,
    IReadOnlyList<TrendBarViewModel> Bars
);

public enum TrendScaleMode : byte
{
    Auto,
    Manual,
}

public enum TrendBarFill : byte
{
    Empty,
    Idle,
    Low,
    Medium,
    High,
    Critical,
}

public readonly record struct TrendBarViewModel(TrendBarFill Fill, double HeightRatio, bool IsLatest);

public enum TrendBarSeverityProfile : byte
{
    RelativeScale,
    InterruptLatencyMicroseconds,
    InterruptExecutionMicroseconds,
    InterruptWindowMilliseconds,
}
