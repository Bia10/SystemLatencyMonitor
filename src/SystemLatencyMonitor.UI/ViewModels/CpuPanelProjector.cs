using System.Diagnostics;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

public sealed class CpuPanelProjector : IDisposable
{
    private const int MaxDriversPerCpu = 32;
    private static readonly long DefaultCoreChartPublishTicks = Math.Max(1L, Stopwatch.Frequency / 4L);

    private readonly CpuRowState[] _cpuStates;
    private readonly CpuCoreTrendState[] _cpuTrendStates;
    private readonly double[] _pendingCoreChartMicroseconds;
    private readonly long _coreChartPublishTicks;
    private readonly double _coreChartWindowMilliseconds;

    private bool _hasInterruptActivity;
    private long _nextCoreChartPublishTimestamp;

    public CpuPanelProjector(int cpuCount)
        : this(cpuCount, DefaultCoreChartPublishTicks) { }

    internal CpuPanelProjector(int cpuCount, long coreChartPublishTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cpuCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(coreChartPublishTicks);

        _cpuStates = new CpuRowState[cpuCount];
        _cpuTrendStates = new CpuCoreTrendState[cpuCount];
        _pendingCoreChartMicroseconds = new double[cpuCount];
        _coreChartPublishTicks = coreChartPublishTicks;
        _coreChartWindowMilliseconds = coreChartPublishTicks * 1000D / Stopwatch.Frequency;

        for (var i = 0; i < _cpuStates.Length; i++)
        {
            _cpuStates[i] = new CpuRowState();
        }
    }

    public int CpuCount => _cpuStates.Length;

    internal CpuRowsSnapshot AccumulateAndBuildSnapshot(SessionInterruptEvent[] chunk, int selectedCpuIndex)
    {
        for (var i = 0; i < chunk.Length; i++)
        {
            var sample = chunk[i];
            if (sample.CpuIndex >= _cpuStates.Length)
            {
                continue;
            }

            _cpuStates[sample.CpuIndex].ApplyEvent(sample);
            _pendingCoreChartMicroseconds[sample.CpuIndex] += sample.DurationMicroseconds;
            _hasInterruptActivity = true;
        }

        if (!_hasInterruptActivity)
        {
            return new CpuRowsSnapshot(null, null, null, "Waiting for per-CPU interrupt activity.");
        }

        var rows = new PooledReadOnlyList<CpuRowSnapshot>(_cpuStates.Length);
        PooledReadOnlyList<CpuDriverRowViewModel>? selectedContributionsLease = null;
        for (var index = 0; index < _cpuStates.Length; index++)
        {
            ref var cpu = ref _cpuStates[index];
            IReadOnlyList<CpuDriverRowViewModel> contributions = Array.Empty<CpuDriverRowViewModel>();
            if (index == selectedCpuIndex)
            {
                selectedContributionsLease = cpu.BuildTopDriverContributions(MaxDriversPerCpu);
                contributions = selectedContributionsLease;
            }

            rows[index] = new CpuRowSnapshot(
                index,
                cpu.TotalInterruptMilliseconds.ToString("N3"),
                cpu.IsrCount,
                cpu.HighestIsrMilliseconds.ToString("N3"),
                cpu.DpcCount,
                cpu.HighestDpcMilliseconds.ToString("N3"),
                cpu.HasInterruptActivity ? cpu.HighestDriverName : "-",
                contributions
            );
        }

        var coreCharts = ShouldPublishCoreCharts() ? BuildCoreCharts() : null;

        return new CpuRowsSnapshot(
            rows,
            coreCharts,
            selectedContributionsLease,
            "Per-CPU rows update on every interrupt event. Click a row to drill into per-driver time on that core."
        );
    }

    public void Dispose()
    {
        for (var index = 0; index < _cpuStates.Length; index++)
        {
            _cpuStates[index].ReturnContributionScratch();
        }
    }

    private bool ShouldPublishCoreCharts()
    {
        var now = Stopwatch.GetTimestamp();
        if (now < _nextCoreChartPublishTimestamp)
        {
            return false;
        }

        _nextCoreChartPublishTimestamp = now + _coreChartPublishTicks;
        return true;
    }

    private PooledReadOnlyList<CpuCoreChartViewModel> BuildCoreCharts()
    {
        var coreCharts = new PooledReadOnlyList<CpuCoreChartViewModel>(_cpuStates.Length);
        for (var index = 0; index < _cpuStates.Length; index++)
        {
            coreCharts[index] = _cpuTrendStates[index]
                .PrepareNextSample(index, _pendingCoreChartMicroseconds[index] / 1000D, _coreChartWindowMilliseconds);
            _pendingCoreChartMicroseconds[index] = 0D;
        }

        return coreCharts;
    }
}
