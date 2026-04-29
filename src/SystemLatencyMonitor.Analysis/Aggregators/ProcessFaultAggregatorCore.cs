using System.Runtime.InteropServices;
using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

/// <summary>
/// Shared aggregation core for process hard-fault and soft-fault events.
/// Window scheduling, PID normalization, process snapshot enrichment, sample emission,
/// and disposal are identical across both aggregators; only event accumulation and
/// sample construction differ.
/// </summary>
internal sealed class ProcessFaultAggregatorCore<TRawEvent, TAccumulator, TSample, TWindowState> : IAsyncDisposable
    where TAccumulator : struct
{
    private const int UnknownProcessNameIndex = -1;
    private const int SystemPid = 4;

    private readonly Subject<IReadOnlyList<TSample>> _subject = new();
    private readonly Dictionary<int, TAccumulator> _accumulators = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _processSnapshots = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _processSnapshotScratch = new();
    private readonly Dictionary<int, int> _pidNameIndex = new();
    private readonly Func<TRawEvent, uint> _getProcessId;
    private readonly Func<TAccumulator, int> _getAccumulatorProcessId;
    private readonly ProcessFaultAccumulatorHandler<TRawEvent, TAccumulator> _accumulate;
    private readonly Func<IReadOnlyCollection<TAccumulator>, TWindowState> _buildWindowState;
    private readonly Func<TAccumulator, ProcessFaultSampleContext, TimeSpan, TWindowState, TSample> _buildSample;
    private readonly IComparer<TSample> _comparer;
    private readonly IDisposable _eventSubscription;
    private readonly IDisposable _processSnapshotSubscription;
    private readonly IProcessSnapshotProvider _processSnapshotProvider;
    private readonly WindowedAggregationPump _windowPump;
    private readonly object _gate = new();
    private readonly TimeSpan _window;

    internal ProcessFaultAggregatorCore(
        Observable<TRawEvent> rawEvents,
        IProcessSnapshotProvider processSnapshotProvider,
        TimeSpan window,
        Func<TRawEvent, uint> getProcessId,
        Func<TAccumulator, int> getAccumulatorProcessId,
        ProcessFaultAccumulatorHandler<TRawEvent, TAccumulator> accumulate,
        Func<IReadOnlyCollection<TAccumulator>, TWindowState> buildWindowState,
        Func<TAccumulator, ProcessFaultSampleContext, TimeSpan, TWindowState, TSample> buildSample,
        IComparer<TSample> comparer
    )
    {
        _processSnapshotProvider = processSnapshotProvider;
        _window = window;
        _getProcessId = getProcessId;
        _getAccumulatorProcessId = getAccumulatorProcessId;
        _accumulate = accumulate;
        _buildWindowState = buildWindowState;
        _buildSample = buildSample;
        _comparer = comparer;
        _windowPump = new WindowedAggregationPump(window, EmitSnapshot);
        _eventSubscription = rawEvents.Subscribe(OnNext);
        _processSnapshotSubscription = processSnapshotProvider.SnapshotCompleted.Subscribe(
            this,
            static (_, self) => self.RefreshProcessSnapshots()
        );
    }

    public Observable<IReadOnlyList<TSample>> Samples => _subject;

    private void OnNext(TRawEvent rawEvent)
    {
        _windowPump.EnsureStarted();

        lock (_gate)
        {
            var pid = NormalizeProcessId(_getProcessId(rawEvent));
            ref var accumulator = ref CollectionsMarshal.GetValueRefOrAddDefault(_accumulators, pid, out _);
            _accumulate(ref accumulator, pid, rawEvent);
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

    private IReadOnlyList<TSample> SnapshotAndReset()
    {
        TSample[] snapshot;

        lock (_gate)
        {
            var windowState = _buildWindowState(_accumulators.Values);
            snapshot = new TSample[_accumulators.Count];
            var count = 0;

            foreach (var accumulator in _accumulators.Values)
            {
                snapshot[count++] = _buildSample(
                    accumulator,
                    ResolveSampleContext(_getAccumulatorProcessId(accumulator)),
                    _window,
                    windowState
                );
            }

            _accumulators.Clear();
        }

        Array.Sort(snapshot, _comparer);
        return snapshot;
    }

    private ProcessFaultSampleContext ResolveSampleContext(int pid)
    {
        var hasMemorySnapshot = _processSnapshots.TryGetValue(pid, out var processSnapshot);
        var nameIndex =
            hasMemorySnapshot ? processSnapshot.ProcessNameIndex
            : _pidNameIndex.TryGetValue(pid, out var cachedName) ? cachedName
            : UnknownProcessNameIndex;

        return new ProcessFaultSampleContext(
            nameIndex,
            hasMemorySnapshot ? processSnapshot.WorkingSetBytes : 0UL,
            hasMemorySnapshot ? processSnapshot.PagefileUsageBytes : 0UL,
            hasMemorySnapshot ? processSnapshot.PrivateBytes : 0UL
        );
    }

    private static int NormalizeProcessId(uint processId) =>
        processId is 0U or uint.MaxValue or > int.MaxValue ? SystemPid : (int)processId;

    public async ValueTask DisposeAsync()
    {
        _eventSubscription.Dispose();
        _processSnapshotSubscription.Dispose();
        await _windowPump.DisposeAsync().ConfigureAwait(false);
        _subject.OnCompleted();
    }
}

internal delegate void ProcessFaultAccumulatorHandler<TRawEvent, TAccumulator>(
    ref TAccumulator accumulator,
    int pid,
    TRawEvent rawEvent
)
    where TAccumulator : struct;

internal readonly record struct ProcessFaultSampleContext(
    int ProcessNameIndex,
    ulong WorkingSetBytes,
    ulong PagefileUsageBytes,
    ulong PrivateBytes
);
