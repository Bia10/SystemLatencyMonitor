using System.Runtime.InteropServices;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public sealed class SoftFaultAggregator : ISoftFaultAggregator
{
    private const int UnknownProcessNameIndex = -1;
    private const int SystemPid = 4;

    private readonly Subject<IReadOnlyList<ProcessSoftFaultSample>> _subject = new();
    private readonly Dictionary<int, SoftFaultAccumulator> _accumulators = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _processSnapshots = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _processSnapshotScratch = new();
    private readonly Dictionary<int, int> _pidNameIndex = new();
    private readonly IDisposable _softFaultSubscription;
    private readonly IDisposable _processSnapshotSubscription;
    private readonly IProcessSnapshotProvider _processSnapshotProvider;
    private readonly WindowedAggregationPump _windowPump;
    private readonly object _gate = new();
    private readonly TimeSpan _window;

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

        _window = window;
        _processSnapshotProvider = processSnapshotProvider;
        _windowPump = new WindowedAggregationPump(window, EmitSnapshot);
        _softFaultSubscription = softFaultEvents.Subscribe(OnSoftFault);
        _processSnapshotSubscription = processSnapshotProvider.SnapshotCompleted.Subscribe(
            this,
            static (_, self) => self.RefreshProcessSnapshots()
        );
    }

    public Observable<IReadOnlyList<ProcessSoftFaultSample>> Samples => _subject;

    private void OnSoftFault(RawSoftPageFaultEvent softFaultEvent)
    {
        _windowPump.EnsureStarted();

        lock (_gate)
        {
            var pid = NormalizeProcessId(softFaultEvent.ProcessId);
            ref var accumulator = ref CollectionsMarshal.GetValueRefOrAddDefault(_accumulators, pid, out _);
            AccumulateSoftFault(ref accumulator, pid, softFaultEvent.Kind);
        }
    }

    private static int NormalizeProcessId(uint processId) =>
        processId is 0U or uint.MaxValue or > int.MaxValue ? SystemPid : (int)processId;

    private static void AccumulateSoftFault(ref SoftFaultAccumulator accumulator, int pid, SoftPageFaultKind kind)
    {
        accumulator.Pid = pid;
        accumulator.Count++;

        switch (kind)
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

    private void EmitSnapshot() => _subject.OnNext(SnapshotAndReset());

    private void RefreshProcessSnapshots()
    {
        lock (_gate)
        {
            _processSnapshotProvider.CopyLatestSnapshotsTo(_processSnapshotScratch);
            foreach (var pair in _processSnapshotScratch)
            {
                _processSnapshots[pair.Key] = pair.Value;
                _pidNameIndex[pair.Key] = pair.Value.ProcessNameIndex;
            }
        }
    }

    private IReadOnlyList<ProcessSoftFaultSample> SnapshotAndReset()
    {
        ProcessSoftFaultSample[] snapshot;

        lock (_gate)
        {
            snapshot = new ProcessSoftFaultSample[_accumulators.Count];
            var count = 0;
            foreach (var accumulator in _accumulators.Values)
            {
                var hasMemorySnapshot = _processSnapshots.TryGetValue(accumulator.Pid, out var processSnapshot);
                var nameIndex =
                    hasMemorySnapshot ? processSnapshot.ProcessNameIndex
                    : _pidNameIndex.TryGetValue(accumulator.Pid, out var cachedName) ? cachedName
                    : UnknownProcessNameIndex;

                snapshot[count++] = new ProcessSoftFaultSample(
                    accumulator.Pid,
                    nameIndex,
                    accumulator.Count,
                    accumulator.Count / _window.TotalSeconds,
                    accumulator.TransitionCount,
                    accumulator.DemandZeroCount,
                    accumulator.CopyOnWriteCount,
                    accumulator.GuardPageCount,
                    hasMemorySnapshot ? processSnapshot.WorkingSetBytes : 0UL,
                    hasMemorySnapshot ? processSnapshot.PagefileUsageBytes : 0UL,
                    hasMemorySnapshot ? processSnapshot.PrivateBytes : 0UL
                );
            }

            _accumulators.Clear();
        }

        Array.Sort(snapshot, ByCountDescending.Instance);
        return snapshot;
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

    public async ValueTask DisposeAsync()
    {
        _softFaultSubscription.Dispose();
        _processSnapshotSubscription.Dispose();
        await _windowPump.DisposeAsync().ConfigureAwait(false);
        _subject.OnCompleted();
    }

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
