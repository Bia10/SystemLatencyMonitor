using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public sealed class SoftFaultAggregator : ISoftFaultAggregator
{
    private readonly ProcessFaultAggregatorCore<
        RawSoftPageFaultEvent,
        SoftFaultAccumulator,
        ProcessSoftFaultSample,
        Unit
    > _core;

    public SoftFaultAggregator(
        Observable<RawSoftPageFaultEvent> softFaultEvents,
        IProcessSnapshotProvider processSnapshotProvider,
        TimeSpan window
    )
    {
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), window, "Aggregation window must be positive.");
        }

        _core = new ProcessFaultAggregatorCore<
            RawSoftPageFaultEvent,
            SoftFaultAccumulator,
            ProcessSoftFaultSample,
            Unit
        >(
            softFaultEvents,
            processSnapshotProvider,
            window,
            static softFaultEvent => softFaultEvent.ProcessId,
            static accumulator => accumulator.Pid,
            AccumulateSoftFault,
            static _ => default,
            BuildSample,
            ByCountDescending.Instance
        );
    }

    public Observable<IReadOnlyList<ProcessSoftFaultSample>> Samples => _core.Samples;

    private static void AccumulateSoftFault(
        ref SoftFaultAccumulator accumulator,
        int pid,
        RawSoftPageFaultEvent softFaultEvent
    )
    {
        accumulator.Pid = pid;
        accumulator.Count++;

        switch (softFaultEvent.Kind)
        {
            case SoftPageFaultKind.TransitionFault:
                accumulator.TransitionCount++;
                break;
            case SoftPageFaultKind.DemandZeroFault:
                accumulator.DemandZeroCount++;
                break;
            case SoftPageFaultKind.CopyOnWrite:
                accumulator.CopyOnWriteCount++;
                break;
            case SoftPageFaultKind.GuardPageFault:
                accumulator.GuardPageCount++;
                break;
        }
    }

    private static ProcessSoftFaultSample BuildSample(
        SoftFaultAccumulator accumulator,
        ProcessFaultSampleContext context,
        TimeSpan window,
        Unit _
    )
    {
        return new ProcessSoftFaultSample(
            accumulator.Pid,
            context.ProcessNameIndex,
            accumulator.Count,
            accumulator.Count / window.TotalSeconds,
            accumulator.TransitionCount,
            accumulator.DemandZeroCount,
            accumulator.CopyOnWriteCount,
            accumulator.GuardPageCount,
            context.WorkingSetBytes,
            context.PagefileUsageBytes,
            context.PrivateBytes
        );
    }

    private sealed class ByCountDescending : IComparer<ProcessSoftFaultSample>
    {
        public static readonly ByCountDescending Instance = new();

        public int Compare(ProcessSoftFaultSample left, ProcessSoftFaultSample right)
        {
            var countComparison = right.SoftFaultCount.CompareTo(left.SoftFaultCount);
            return countComparison != 0
                ? countComparison
                : right.DemandZeroFaultCount.CompareTo(left.DemandZeroFaultCount);
        }
    }

    public ValueTask DisposeAsync() => _core.DisposeAsync();

    private struct SoftFaultAccumulator
    {
        public int Pid;
        public long Count;
        public long TransitionCount;
        public long DemandZeroCount;
        public long CopyOnWriteCount;
        public long GuardPageCount;
    }
}
