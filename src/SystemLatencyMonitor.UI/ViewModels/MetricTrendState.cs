using System.Runtime.CompilerServices;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class MetricTrendState
{
    internal const int HistoryCapacity = 1000;

    private const int DefaultWindowBudget = 96;

    private const double MinBarRatio = 0.04D;

    private readonly string _unitSuffix;
    private readonly string _emptyCaption;
    private readonly string _sampleLabelPlural;
    private readonly double _minScale;
    private readonly bool _showDetailText;
    private readonly TrendBarSeverityProfile _severityProfile;
    private readonly object _stateGate = new();
    private readonly double[] _history = new double[HistoryCapacity];

    private int _historyCount;
    private int _historyHead;
    private int _historyWindowBudget = DefaultWindowBudget;
    private int _configVersion;
    private double _manualScale = double.NaN;
    private double _lastAutoScale = double.NaN;
    private TrendScaleMode _scaleMode;

    // Format caches: re-format only when the value changes beyond N3 epsilon (5e-4).
    private double _cachedCurrent = double.NaN;
    private string _cachedCurrentText = "-";
    private double _cachedMinimum = double.NaN;
    private string _cachedMinimumText = "-";
    private double _cachedMean = double.NaN;
    private string _cachedMeanText = "-";
    private double _cachedMedian = double.NaN;
    private string _cachedMedianText = "-";
    private double _cachedStdDev = double.NaN;
    private string _cachedStdDevText = "-";
    private double _cachedP95 = double.NaN;
    private string _cachedP95Text = "-";
    private double _cachedP99 = double.NaN;
    private string _cachedP99Text = "-";
    private double _cachedPeak = double.NaN;
    private string _cachedPeakText = "-";
    private double _cachedScale = double.NaN;
    private TrendScaleMode _cachedScaleMode;
    private string _cachedAutoScaleText = string.Empty;

    public MetricTrendState(
        string unitSuffix,
        string emptyCaption,
        string sampleLabelPlural,
        double minScale,
        bool showDetailText,
        TrendBarSeverityProfile severityProfile
    )
    {
        _unitSuffix = unitSuffix;
        _emptyCaption = emptyCaption;
        _sampleLabelPlural = sampleLabelPlural;
        _minScale = minScale;
        _showDetailText = showDetailText;
        _severityProfile = severityProfile;
    }

    public void AppendSample(double value)
    {
        lock (_stateGate)
        {
            AppendSampleCore(value);
        }
    }

    public MetricTrendSnapshot CreateDisplaySnapshot(string detailText)
    {
        lock (_stateGate)
        {
            return CreateSnapshot(NormalizeDetailText(detailText));
        }
    }

    public MetricTrendSnapshot PrepareNextSample(double value, string detailText)
    {
        lock (_stateGate)
        {
            AppendSampleCore(value);
            return CreateSnapshot(NormalizeDetailText(detailText));
        }
    }

    public MetricTrendSnapshot CycleWindowBudget(string detailText)
    {
        lock (_stateGate)
        {
            _historyWindowBudget = NextWindowBudget(_historyWindowBudget);
            _configVersion++;
            return CreateSnapshot(NormalizeDetailText(detailText));
        }
    }

    public MetricTrendSnapshot ToggleScaleMode(string detailText)
    {
        lock (_stateGate)
        {
            if (_scaleMode == TrendScaleMode.Auto)
            {
                _manualScale = double.IsNaN(_lastAutoScale) ? _minScale : _lastAutoScale;
                _scaleMode = TrendScaleMode.Manual;
            }
            else
            {
                _scaleMode = TrendScaleMode.Auto;
            }

            _configVersion++;
            return CreateSnapshot(NormalizeDetailText(detailText));
        }
    }

    public bool IsCurrentConfiguration(int configurationVersion)
    {
        lock (_stateGate)
        {
            return configurationVersion == _configVersion;
        }
    }

    private void AppendSampleCore(double value)
    {
        if (_historyCount < HistoryCapacity)
        {
            _history[_historyCount++] = value;
        }
        else
        {
            _history[_historyHead] = value;
            _historyHead = (_historyHead + 1) % HistoryCapacity;
        }
    }

    private double HistoryAt(int index) => _history[(_historyHead + index) % HistoryCapacity];

    private double VisibleHistoryAt(int visibleIndex, int visibleHistoryCount) =>
        HistoryAt((_historyCount - visibleHistoryCount) + visibleIndex);

    private string NormalizeDetailText(string detailText) =>
        !_showDetailText ? string.Empty
        : string.IsNullOrWhiteSpace(detailText) ? _emptyCaption
        : detailText;

    [SkipLocalsInit]
    private MetricTrendSnapshot CreateSnapshot(string detailText)
    {
        var visibleHistoryCount = Math.Min(_historyCount, _historyWindowBudget);
        var peak = 0D;
        var positiveHistoryCount = 0;
        var sum = 0D;

        for (var index = 0; index < visibleHistoryCount; index++)
        {
            var value = VisibleHistoryAt(index, visibleHistoryCount);
            if (value > peak)
            {
                peak = value;
            }

            if (value > 0D)
            {
                positiveHistoryCount++;
            }

            sum += value;
        }

        if (visibleHistoryCount == 0)
        {
            _lastAutoScale = _minScale;
            var emptyScale =
                _scaleMode == TrendScaleMode.Manual ? (_manualScale > 0D ? _manualScale : _minScale) : _minScale;
            var barsLease = CreateBarSnapshot(emptyScale, visibleHistoryCount);
            return new MetricTrendSnapshot(
                _configVersion,
                _emptyCaption,
                detailText,
                "-",
                "-",
                "-",
                "-",
                "-",
                "-",
                "-",
                "-",
                GetOrFormatScaleText(emptyScale),
                "n = 0",
                FormatWindowBudgetText(_historyWindowBudget),
                barsLease,
                barsLease
            );
        }

        Span<double> sorted = stackalloc double[HistoryCapacity];
        CopySortedHistory(sorted, visibleHistoryCount);
        var mean = sum / visibleHistoryCount;
        var autoScale = TrendScaling.ComputeRobustAutoScale(
            sorted,
            visibleHistoryCount,
            positiveHistoryCount,
            peak,
            _minScale
        );
        _lastAutoScale = autoScale;
        var scale = _scaleMode == TrendScaleMode.Manual ? (_manualScale > 0D ? _manualScale : _minScale) : autoScale;
        var snapshotBars = CreateBarSnapshot(scale, visibleHistoryCount);

        return new MetricTrendSnapshot(
            _configVersion,
            $"Last {visibleHistoryCount:N0} {_sampleLabelPlural}. Population stats are computed on the rolling history.",
            detailText,
            GetOrFormat(
                VisibleHistoryAt(visibleHistoryCount - 1, visibleHistoryCount),
                ref _cachedCurrent,
                ref _cachedCurrentText
            ),
            GetOrFormat(sorted[0], ref _cachedMinimum, ref _cachedMinimumText),
            GetOrFormat(mean, ref _cachedMean, ref _cachedMeanText),
            GetOrFormat(ComputeMedian(sorted, visibleHistoryCount), ref _cachedMedian, ref _cachedMedianText),
            GetOrFormat(
                ComputePopulationStandardDeviation(mean, visibleHistoryCount),
                ref _cachedStdDev,
                ref _cachedStdDevText
            ),
            GetOrFormat(ComputePercentile(sorted, visibleHistoryCount, 0.95D), ref _cachedP95, ref _cachedP95Text),
            GetOrFormat(ComputePercentile(sorted, visibleHistoryCount, 0.99D), ref _cachedP99, ref _cachedP99Text),
            GetOrFormat(peak, ref _cachedPeak, ref _cachedPeakText),
            GetOrFormatScaleText(scale),
            $"n = {visibleHistoryCount:N0}",
            FormatWindowBudgetText(_historyWindowBudget),
            snapshotBars,
            snapshotBars
        );
    }

    private PooledTrendBars CreateBarSnapshot(double scale, int visibleHistoryCount)
    {
        var bars = new PooledTrendBars(_historyWindowBudget);
        var historyOffset = _historyWindowBudget - visibleHistoryCount;
        for (var index = 0; index < _historyWindowBudget; index++)
        {
            var hasSample = index >= historyOffset;
            var sampleIndex = index - historyOffset;
            var sampleValue = hasSample ? VisibleHistoryAt(sampleIndex, visibleHistoryCount) : 0D;
            var isLatest = hasSample && sampleIndex == visibleHistoryCount - 1;
            var ratio = scale <= 0D ? 0D : Math.Clamp(sampleValue / scale, 0D, 1D);

            bars[index] = new TrendBarViewModel(
                !hasSample ? TrendBarFill.Empty : TrendBarStyling.Classify(sampleValue, scale, _severityProfile),
                hasSample ? Math.Max(MinBarRatio, ratio) : MinBarRatio,
                isLatest
            );
        }

        return bars;
    }

    private void CopySortedHistory(Span<double> sorted, int visibleHistoryCount)
    {
        for (var index = 0; index < visibleHistoryCount; index++)
        {
            sorted[index] = VisibleHistoryAt(index, visibleHistoryCount);
        }

        for (var index = 1; index < visibleHistoryCount; index++)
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
    }

    private static double ComputeMedian(ReadOnlySpan<double> sorted, int visibleHistoryCount)
    {
        if ((visibleHistoryCount & 1) != 0)
        {
            return sorted[visibleHistoryCount / 2];
        }

        var upperIndex = visibleHistoryCount / 2;
        return (sorted[upperIndex - 1] + sorted[upperIndex]) / 2D;
    }

    private static double ComputePercentile(ReadOnlySpan<double> sorted, int visibleHistoryCount, double percentile) =>
        TrendScaling.ComputePercentile(sorted, visibleHistoryCount, percentile);

    private double ComputePopulationStandardDeviation(double mean, int visibleHistoryCount)
    {
        var varianceSum = 0D;
        for (var index = 0; index < visibleHistoryCount; index++)
        {
            var delta = VisibleHistoryAt(index, visibleHistoryCount) - mean;
            varianceSum += delta * delta;
        }

        return Math.Sqrt(varianceSum / visibleHistoryCount);
    }

    private static int NextWindowBudget(int currentBudget)
    {
        var options = WindowBudgetOptions;
        for (var index = 0; index < options.Length; index++)
        {
            if (options[index] != currentBudget)
            {
                continue;
            }

            return options[(index + 1) % options.Length];
        }

        return DefaultWindowBudget;
    }

    private static ReadOnlySpan<int> WindowBudgetOptions => [48, 96, 144, 192, 288, 384, 576, 768, 1000];

    private static string FormatWindowBudgetText(int budget) => $"Window {budget:N0}";

    private string FormatValue(double value) => $"{value:N3} {_unitSuffix}";

    private string GetOrFormat(double value, ref double cachedValue, ref string cachedText)
    {
        if (Math.Abs(value - cachedValue) <= 5e-4D)
        {
            return cachedText;
        }

        cachedValue = value;
        return cachedText = FormatValue(value);
    }

    private string GetOrFormatScaleText(double scale)
    {
        if (Math.Abs(scale - _cachedScale) <= 5e-4D && _cachedScaleMode == _scaleMode)
        {
            return _cachedAutoScaleText;
        }

        _cachedScale = scale;
        _cachedScaleMode = _scaleMode;
        return _cachedAutoScaleText =
            $"{(_scaleMode == TrendScaleMode.Auto ? "Auto-scale" : "Manual-scale")} {FormatValue(scale)}";
    }
}
