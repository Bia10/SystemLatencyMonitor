using System.Buffers;
using System.Runtime.CompilerServices;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.UI.ViewModels;

internal struct CpuRowState
{
    private static readonly IComparer<KeyValuePair<string, CpuDriverAccumulator>> DriverContributionComparer = Comparer<
        KeyValuePair<string, CpuDriverAccumulator>
    >.Create(CompareDriverContribution);

    private Dictionary<string, CpuDriverAccumulator>? _driverAccumulators;
    private KeyValuePair<string, CpuDriverAccumulator>[]? _driverAccumulatorScratch;

    public double TotalInterruptMilliseconds { get; private set; }

    public long IsrCount { get; private set; }

    public double HighestIsrMilliseconds { get; private set; }

    public long DpcCount { get; private set; }

    public double HighestDpcMilliseconds { get; private set; }

    public string HighestDriverName { get; private set; }

    public bool HasInterruptActivity => IsrCount != 0 || DpcCount != 0;

    public void ApplyEvent(SessionInterruptEvent sample)
    {
        var durationMilliseconds = sample.DurationMicroseconds / 1000D;
        TotalInterruptMilliseconds += durationMilliseconds;

        if (!HasInterruptActivity || sample.DurationMicroseconds >= CurrentPeakMicroseconds())
        {
            HighestDriverName = string.IsNullOrWhiteSpace(sample.Driver.Name) ? "unknown" : sample.Driver.Name;
        }

        switch (sample.Kind)
        {
            case SessionInterruptKind.Isr:
                IsrCount++;
                HighestIsrMilliseconds = Math.Max(HighestIsrMilliseconds, durationMilliseconds);
                break;

            case SessionInterruptKind.Dpc:
                DpcCount++;
                HighestDpcMilliseconds = Math.Max(HighestDpcMilliseconds, durationMilliseconds);
                break;
        }

        _driverAccumulators ??= new Dictionary<string, CpuDriverAccumulator>(StringComparer.Ordinal);
        var driverIdentity = sample.Driver.Identity;
        if (!_driverAccumulators.TryGetValue(driverIdentity, out var accumulator))
        {
            accumulator = new CpuDriverAccumulator(HighestDriverName);
        }

        accumulator.Apply(sample, durationMilliseconds);
        _driverAccumulators[driverIdentity] = accumulator;
    }

    public PooledReadOnlyList<CpuDriverRowViewModel> BuildTopDriverContributions(int maxRows)
    {
        if (_driverAccumulators is null || _driverAccumulators.Count == 0)
        {
            return new PooledReadOnlyList<CpuDriverRowViewModel>(0);
        }

        var pairCount = CopyDriverAccumulators();
        Array.Sort(_driverAccumulatorScratch!, 0, pairCount, DriverContributionComparer);

        var totalMs = TotalInterruptMilliseconds;
        var rowCount = Math.Min(pairCount, maxRows);
        var rows = new PooledReadOnlyList<CpuDriverRowViewModel>(rowCount);
        for (var i = 0; i < rowCount; i++)
        {
            var acc = _driverAccumulatorScratch![i].Value;
            var sharePercent = totalMs <= 0D ? 0D : acc.TotalMilliseconds / totalMs * 100D;
            rows[i] = new CpuDriverRowViewModel(
                acc.DriverName,
                acc.IsrCount,
                acc.DpcCount,
                acc.IsrMilliseconds.ToString("N3"),
                acc.DpcMilliseconds.ToString("N3"),
                acc.TotalMilliseconds.ToString("N3"),
                acc.PeakMicroseconds.ToString("N3"),
                sharePercent.ToString("N2")
            );
        }

        return rows;
    }

    private int CopyDriverAccumulators()
    {
        EnsureContributionCapacity(_driverAccumulators!.Count);
        var index = 0;
        foreach (var pair in _driverAccumulators)
        {
            _driverAccumulatorScratch![index++] = pair;
        }

        return index;
    }

    private void EnsureContributionCapacity(int capacity)
    {
        if (_driverAccumulatorScratch is not null && _driverAccumulatorScratch.Length >= capacity)
        {
            return;
        }

        var replacement = ArrayPool<KeyValuePair<string, CpuDriverAccumulator>>.Shared.Rent(capacity);
        ReturnContributionScratch();
        _driverAccumulatorScratch = replacement;
    }

    public void ReturnContributionScratch()
    {
        if (_driverAccumulatorScratch is null)
        {
            return;
        }

        ArrayPool<KeyValuePair<string, CpuDriverAccumulator>>.Shared.Return(_driverAccumulatorScratch);
        _driverAccumulatorScratch = null;
    }

    private static int CompareDriverContribution(
        KeyValuePair<string, CpuDriverAccumulator> left,
        KeyValuePair<string, CpuDriverAccumulator> right
    ) => right.Value.TotalMilliseconds.CompareTo(left.Value.TotalMilliseconds);

    private double CurrentPeakMicroseconds() => Math.Max(HighestIsrMilliseconds, HighestDpcMilliseconds) * 1000D;
}

internal struct CpuDriverAccumulator
{
    public CpuDriverAccumulator(string driverName)
    {
        DriverName = driverName;
    }

    public string DriverName;
    public long IsrCount;
    public long DpcCount;
    public double IsrMilliseconds;
    public double DpcMilliseconds;
    public double PeakMicroseconds;

    public readonly double TotalMilliseconds => IsrMilliseconds + DpcMilliseconds;

    public void Apply(SessionInterruptEvent sample, double durationMilliseconds)
    {
        if (sample.DurationMicroseconds > PeakMicroseconds)
        {
            PeakMicroseconds = sample.DurationMicroseconds;
        }

        switch (sample.Kind)
        {
            case SessionInterruptKind.Isr:
                IsrCount++;
                IsrMilliseconds += durationMilliseconds;
                break;

            case SessionInterruptKind.Dpc:
                DpcCount++;
                DpcMilliseconds += durationMilliseconds;
                break;
        }
    }
}

internal readonly record struct CpuRowsSnapshot(
    PooledReadOnlyList<CpuRowSnapshot>? Rows,
    PooledReadOnlyList<CpuCoreChartViewModel>? CoreCharts,
    PooledReadOnlyList<CpuDriverRowViewModel>? SelectedContributions,
    string EmptyStateText
);

internal unsafe struct CpuCoreTrendState
{
    private const int HistoryCapacity = 48;
    private const double MinScaleMs = 0.05D;
    private const double MinBarRatio = 0.04D;

    private fixed double _history[HistoryCapacity];
    private int _historyCount;
    private int _historyHead;
    private double _peakWindowMilliseconds;
    private double _sessionTotalMilliseconds;

    public CpuCoreChartViewModel PrepareNextSample(
        int cpuIndex,
        double windowMilliseconds,
        double windowDurationMilliseconds
    )
    {
        AppendHistory(windowMilliseconds);

        _sessionTotalMilliseconds += windowMilliseconds;
        _peakWindowMilliseconds = Math.Max(_peakWindowMilliseconds, windowMilliseconds);

        var currentWindowPercent = CalculateWindowUtilizationPercent(windowMilliseconds, windowDurationMilliseconds);
        var peakWindowPercent = CalculateWindowUtilizationPercent(_peakWindowMilliseconds, windowDurationMilliseconds);

        return new CpuCoreChartViewModel(
            cpuIndex,
            FormatWindowText(windowMilliseconds, currentWindowPercent),
            FormatPeakWindowText(_peakWindowMilliseconds, peakWindowPercent),
            FormatSessionTotalText(_sessionTotalMilliseconds),
            CreateSparklineToolTip(
                windowDurationMilliseconds,
                windowMilliseconds,
                currentWindowPercent,
                _peakWindowMilliseconds,
                peakWindowPercent,
                _sessionTotalMilliseconds
            ),
            CreateBarSnapshot(windowDurationMilliseconds)
        );
    }

    private void AppendHistory(double windowMilliseconds)
    {
        fixed (double* history = _history)
        {
            if (_historyCount < HistoryCapacity)
            {
                history[(_historyHead + _historyCount) % HistoryCapacity] = windowMilliseconds;
                _historyCount++;
                return;
            }

            history[_historyHead] = windowMilliseconds;
            _historyHead = (_historyHead + 1) % HistoryCapacity;
        }
    }

    private double HistoryAt(int index)
    {
        fixed (double* history = _history)
        {
            return history[(_historyHead + index) % HistoryCapacity];
        }
    }

    private PooledTrendBars CreateBarSnapshot(double windowDurationMilliseconds)
    {
        var bars = new PooledTrendBars(HistoryCapacity);
        Span<double> sorted = stackalloc double[HistoryCapacity];
        var peak = 0D;
        var positiveHistoryCount = 0;
        for (var index = 0; index < _historyCount; index++)
        {
            var value = HistoryAt(index);
            sorted[index] = value;
            if (value > peak)
            {
                peak = value;
            }

            if (value > 0D)
            {
                positiveHistoryCount++;
            }
        }

        for (var index = 1; index < _historyCount; index++)
        {
            var current = sorted[index];
            var cursor = index - 1;
            while (cursor >= 0 && sorted[cursor] > current)
            {
                sorted[cursor + 1] = sorted[cursor];
                cursor--;
            }

            sorted[cursor + 1] = current;
        }

        var scale = TrendScaling.ComputeRobustAutoScale(sorted, _historyCount, positiveHistoryCount, peak, MinScaleMs);

        var historyOffset = HistoryCapacity - _historyCount;
        for (var index = 0; index < HistoryCapacity; index++)
        {
            var hasSample = index >= historyOffset;
            var sampleIndex = index - historyOffset;
            var sampleValue = hasSample ? HistoryAt(sampleIndex) : 0D;
            var isLatest = hasSample && sampleIndex == _historyCount - 1;
            var ratio = scale <= 0D ? 0D : Math.Clamp(sampleValue / scale, 0D, 1D);

            bars[index] = new TrendBarViewModel(
                !hasSample
                    ? TrendBarFill.Empty
                    : TrendBarStyling.ClassifyCpuInterruptWindowUtilization(sampleValue, windowDurationMilliseconds),
                hasSample ? Math.Max(MinBarRatio, ratio) : MinBarRatio,
                isLatest
            );
        }

        return bars;
    }

    private static double CalculateWindowUtilizationPercent(
        double windowMilliseconds,
        double windowDurationMilliseconds
    ) => windowDurationMilliseconds <= 0D ? 0D : windowMilliseconds / windowDurationMilliseconds * 100D;

    private static string FormatWindowText(double windowMilliseconds, double utilizationPercent) =>
        $"{windowMilliseconds:N3} ms ({utilizationPercent:N2}%)";

    private static string FormatPeakWindowText(double peakWindowMilliseconds, double utilizationPercent) =>
        $"Peak {peakWindowMilliseconds:N3} ms ({utilizationPercent:N2}%)";

    private static string FormatSessionTotalText(double sessionTotalMilliseconds) =>
        $"Total {sessionTotalMilliseconds:N3} ms";

    private static string CreateSparklineToolTip(
        double windowDurationMilliseconds,
        double currentWindowMilliseconds,
        double currentWindowPercent,
        double peakWindowMilliseconds,
        double peakWindowPercent,
        double sessionTotalMilliseconds
    ) =>
        $"Per-{windowDurationMilliseconds:N0} ms interrupt time for this CPU. Current window {currentWindowMilliseconds:N3} ms ({currentWindowPercent:N2}% of one core). Peak window {peakWindowMilliseconds:N3} ms ({peakWindowPercent:N2}%). Total session {sessionTotalMilliseconds:N3} ms. Colors use per-window CPU interrupt utilization, not single ISR/DPC routine duration.";
}
