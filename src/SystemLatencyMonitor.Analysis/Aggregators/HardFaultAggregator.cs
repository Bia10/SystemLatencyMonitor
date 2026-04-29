using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public sealed class HardFaultAggregator : IHardFaultAggregator
{
    private readonly ProcessFaultAggregatorCore<
        RawHardFaultEvent,
        HardFaultAccumulator,
        ProcessHardFaultSample,
        double
    > _core;

    public HardFaultAggregator(
        Observable<RawHardFaultEvent> hardFaultEvents,
        IProcessSnapshotProvider processSnapshotProvider,
        TimeSpan window
    )
    {
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), window, "Aggregation window must be positive.");
        }

        _core = new ProcessFaultAggregatorCore<RawHardFaultEvent, HardFaultAccumulator, ProcessHardFaultSample, double>(
            hardFaultEvents,
            processSnapshotProvider,
            window,
            static hardFaultEvent => hardFaultEvent.ProcessId,
            static accumulator => accumulator.Pid,
            AccumulateHardFault,
            ComputeTotalStallMilliseconds,
            BuildSample,
            ByStallDescending.Instance
        );
    }

    public Observable<IReadOnlyList<ProcessHardFaultSample>> Samples => _core.Samples;

    private static void AccumulateHardFault(
        ref HardFaultAccumulator accumulator,
        int pid,
        RawHardFaultEvent hardFaultEvent
    )
    {
        accumulator.Pid = pid;
        accumulator.Count++;
        accumulator.TotalStallMilliseconds += hardFaultEvent.ElapsedMilliseconds;
        accumulator.TotalReadBytes += hardFaultEvent.ByteCount;
        if (hardFaultEvent.ElapsedMilliseconds > accumulator.PeakStallMilliseconds)
        {
            accumulator.PeakStallMilliseconds = hardFaultEvent.ElapsedMilliseconds;
        }

        if (!string.IsNullOrWhiteSpace(hardFaultEvent.FileName))
        {
            accumulator.LatestFileName = hardFaultEvent.FileName;
        }
    }

    private static double ComputeTotalStallMilliseconds(IReadOnlyCollection<HardFaultAccumulator> accumulators)
    {
        var totalStallMilliseconds = 0D;
        foreach (var accumulator in accumulators)
        {
            totalStallMilliseconds += accumulator.TotalStallMilliseconds;
        }

        return totalStallMilliseconds;
    }

    private static ProcessHardFaultSample BuildSample(
        HardFaultAccumulator accumulator,
        ProcessFaultSampleContext context,
        TimeSpan window,
        double totalStallMilliseconds
    )
    {
        var averageStallMilliseconds =
            accumulator.Count == 0 ? 0D : accumulator.TotalStallMilliseconds / accumulator.Count;
        var stallSharePercent =
            totalStallMilliseconds <= 0D ? 0D : accumulator.TotalStallMilliseconds / totalStallMilliseconds * 100D;
        var overheadPercent =
            window.TotalMilliseconds <= 0D ? 0D : accumulator.TotalStallMilliseconds / window.TotalMilliseconds * 100D;

        return new ProcessHardFaultSample(
            accumulator.Pid,
            context.ProcessNameIndex,
            accumulator.Count,
            accumulator.Count / window.TotalSeconds,
            accumulator.TotalStallMilliseconds,
            averageStallMilliseconds,
            accumulator.PeakStallMilliseconds,
            stallSharePercent,
            overheadPercent,
            accumulator.TotalReadBytes,
            context.WorkingSetBytes,
            context.PagefileUsageBytes,
            context.PrivateBytes,
            accumulator.LatestFileName
        );
    }

    private sealed class ByStallDescending : IComparer<ProcessHardFaultSample>
    {
        public static readonly ByStallDescending Instance = new();

        public int Compare(ProcessHardFaultSample left, ProcessHardFaultSample right)
        {
            var stallComparison = right.TotalStallMilliseconds.CompareTo(left.TotalStallMilliseconds);
            return stallComparison != 0
                ? stallComparison
                : right.PeakStallMilliseconds.CompareTo(left.PeakStallMilliseconds);
        }
    }

    public ValueTask DisposeAsync() => _core.DisposeAsync();

    private struct HardFaultAccumulator
    {
        public int Pid;
        public long Count;
        public double TotalStallMilliseconds;
        public double PeakStallMilliseconds;
        public ulong TotalReadBytes;
        public string? LatestFileName;
    }
}
