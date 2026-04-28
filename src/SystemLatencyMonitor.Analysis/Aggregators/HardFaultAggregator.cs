using System.Runtime.InteropServices;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public sealed class HardFaultAggregator : IHardFaultAggregator
{
    private const int UnknownProcessNameIndex = -1;
    private const int SystemPid = 4;

    private readonly Subject<IReadOnlyList<ProcessHardFaultSample>> _subject = new();
    private readonly Dictionary<int, HardFaultAccumulator> _accumulators = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _processSnapshots = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _processSnapshotScratch = new();
    private readonly Dictionary<int, int> _pidNameIndex = new();
    private readonly IDisposable _hardFaultSubscription;
    private readonly IDisposable _processSnapshotSubscription;
    private readonly SystemLatencyMonitor.Domain.IProcessSnapshotProvider _processSnapshotProvider;
    private readonly WindowedAggregationPump _windowPump;
    private readonly object _gate = new();
    private readonly TimeSpan _window;

    public HardFaultAggregator(
        Observable<RawHardFaultEvent> hardFaultEvents,
        SystemLatencyMonitor.Domain.IProcessSnapshotProvider processSnapshotProvider,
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
        _hardFaultSubscription = hardFaultEvents.Subscribe(OnHardFault);
        _processSnapshotSubscription = processSnapshotProvider.SnapshotCompleted.Subscribe(
            this,
            static (_, self) => self.RefreshProcessSnapshots()
        );
    }

    public Observable<IReadOnlyList<ProcessHardFaultSample>> Samples => _subject;

    private void OnHardFault(RawHardFaultEvent hardFaultEvent)
    {
        _windowPump.EnsureStarted();

        lock (_gate)
        {
            var pid = NormalizeProcessId(hardFaultEvent.ProcessId);
            ref var accumulator = ref CollectionsMarshal.GetValueRefOrAddDefault(_accumulators, pid, out _);
            AccumulateHardFault(ref accumulator, pid, in hardFaultEvent);
        }
    }

    private static int NormalizeProcessId(uint processId) =>
        processId is 0U or uint.MaxValue or > int.MaxValue ? SystemPid : (int)processId;

    private static void AccumulateHardFault(
        ref HardFaultAccumulator accumulator,
        int pid,
        in RawHardFaultEvent hardFaultEvent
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

    private IReadOnlyList<ProcessHardFaultSample> SnapshotAndReset()
    {
        var windowMilliseconds = _window.TotalMilliseconds;
        ProcessHardFaultSample[] snapshot;

        lock (_gate)
        {
            var totalStallMilliseconds = 0D;
            foreach (var accumulator in _accumulators.Values)
            {
                totalStallMilliseconds += accumulator.TotalStallMilliseconds;
            }

            snapshot = new ProcessHardFaultSample[_accumulators.Count];
            var count = 0;
            foreach (var accumulator in _accumulators.Values)
            {
                var hasMemorySnapshot = _processSnapshots.TryGetValue(accumulator.Pid, out var processSnapshot);
                var nameIndex =
                    hasMemorySnapshot ? processSnapshot.ProcessNameIndex
                    : _pidNameIndex.TryGetValue(accumulator.Pid, out var cachedName) ? cachedName
                    : UnknownProcessNameIndex;

                var averageStallMilliseconds =
                    accumulator.Count == 0 ? 0D : accumulator.TotalStallMilliseconds / accumulator.Count;
                var stallSharePercent =
                    totalStallMilliseconds <= 0D
                        ? 0D
                        : accumulator.TotalStallMilliseconds / totalStallMilliseconds * 100D;
                var overheadPercent =
                    windowMilliseconds <= 0D ? 0D : accumulator.TotalStallMilliseconds / windowMilliseconds * 100D;

                snapshot[count++] = new ProcessHardFaultSample(
                    accumulator.Pid,
                    nameIndex,
                    accumulator.Count,
                    accumulator.Count / _window.TotalSeconds,
                    accumulator.TotalStallMilliseconds,
                    averageStallMilliseconds,
                    accumulator.PeakStallMilliseconds,
                    stallSharePercent,
                    overheadPercent,
                    accumulator.TotalReadBytes,
                    hasMemorySnapshot ? processSnapshot.WorkingSetBytes : 0UL,
                    hasMemorySnapshot ? processSnapshot.PagefileUsageBytes : 0UL,
                    hasMemorySnapshot ? processSnapshot.PrivateBytes : 0UL,
                    accumulator.LatestFileName
                );
            }

            _accumulators.Clear();
        }

        Array.Sort(snapshot, ByStallDescending.Instance);
        return snapshot;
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

    public async ValueTask DisposeAsync()
    {
        _hardFaultSubscription.Dispose();
        _processSnapshotSubscription.Dispose();
        await _windowPump.DisposeAsync().ConfigureAwait(false);
        _subject.OnCompleted();
    }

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
