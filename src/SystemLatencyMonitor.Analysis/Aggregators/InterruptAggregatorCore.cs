using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

/// <summary>
/// Shared aggregation core for DPC and ISR interrupt events.
/// Slot mapping, accumulation, periodic snapshot emission, and disposal are identical
/// for both interrupt types; only the raw-event extraction and sample-construction differ.
/// Those are supplied as delegates so the raw event types remain plain data records.
/// </summary>
internal sealed class InterruptAggregatorCore<TRawEvent, TSample> : IAsyncDisposable
{
    private const int MaxDriversPerWindow = DriverRegistry.OverflowIndex + 2;
    private const int OverflowSlot = MaxDriversPerWindow - 1;

    // +1 to map the unknown driverIndex (-1) into array index 0.
    private const int SlotMapLength = DriverRegistry.OverflowIndex + 2;

    private readonly Subject<IReadOnlyList<TSample>> _subject = new();
    private readonly InterruptAccumulator[] _accumulators = new InterruptAccumulator[MaxDriversPerWindow];

    // O(1) reverse lookup: driverIndex (offset by +1) -> accumulator slot, -1 if unmapped.
    private readonly int[] _driverIndexToSlot = new int[SlotMapLength];
    private readonly IDriverAddressResolver _resolver;
    private readonly Func<
        TRawEvent,
        (ulong RoutineAddress, double DurationMicroseconds, long TimestampQpc)
    > _extractEvent;
    private readonly Func<InterruptAccumulator, TimeSpan, TSample> _buildSample;
    private readonly IComparer<TSample> _comparer;
    private readonly IDisposable _subscription;
    private readonly WindowedAggregationPump _windowPump;
    private readonly object _gate = new();
    private readonly TimeSpan _window;
    private int _distinctCount;

    internal InterruptAggregatorCore(
        Observable<TRawEvent> rawEvents,
        IDriverAddressResolver resolver,
        TimeSpan window,
        Func<TRawEvent, (ulong RoutineAddress, double DurationMicroseconds, long TimestampQpc)> extractEvent,
        Func<InterruptAccumulator, TimeSpan, TSample> buildSample,
        IComparer<TSample> comparer
    )
    {
        _resolver = resolver;
        _window = window;
        _extractEvent = extractEvent;
        _buildSample = buildSample;
        _comparer = comparer;
        _windowPump = new WindowedAggregationPump(window, EmitSnapshot);
        ResetAccumulators(_accumulators.Length);
        Array.Fill(_driverIndexToSlot, -1);
        _subscription = rawEvents.Subscribe(OnNext);
    }

    public Observable<IReadOnlyList<TSample>> Samples => _subject;

    private void OnNext(TRawEvent rawEvent)
    {
        _windowPump.EnsureStarted();

        var (routineAddress, microseconds, timestampQpc) = _extractEvent(rawEvent);
        var driverIndex = NormalizeDriverIndex(_resolver.Resolve(routineAddress));

        lock (_gate)
        {
            var slot = FindOrAddSlot(driverIndex);
            if (slot < 0)
            {
                return;
            }

            ref var accumulator = ref _accumulators[slot];
            accumulator.DriverIndex = driverIndex;
            accumulator.Apply(microseconds, timestampQpc);
        }
    }

    private void EmitSnapshot() => _subject.OnNext(SnapshotAndReset());

    private IReadOnlyList<TSample> SnapshotAndReset()
    {
        TSample[] snapshot;

        lock (_gate)
        {
            snapshot = new TSample[_distinctCount];
            var count = snapshot.Length;
            for (int index = 0; index < count; index++)
            {
                snapshot[index] = _buildSample(_accumulators[index], _window);
            }

            ResetAccumulators(count);
            Array.Fill(_driverIndexToSlot, -1);
            _distinctCount = 0;
        }

        Array.Sort(snapshot, _comparer);
        return snapshot;
    }

    private int FindOrAddSlot(int driverIndex)
    {
        // Map driverIndex range [-1 .. OverflowIndex] into [0 .. SlotMapLength-1].
        var key = driverIndex + 1;
        if ((uint)key >= (uint)_driverIndexToSlot.Length)
        {
            return -1;
        }

        var slot = _driverIndexToSlot[key];
        if (slot >= 0)
        {
            return slot;
        }

        if (_distinctCount >= OverflowSlot)
        {
            var overflowKey = DriverRegistry.OverflowIndex + 1;
            slot = _driverIndexToSlot[overflowKey];
            if (slot >= 0)
            {
                return slot;
            }

            slot = OverflowSlot;
            _driverIndexToSlot[overflowKey] = slot;
            _accumulators[slot].DriverIndex = DriverRegistry.OverflowIndex;
            if (_distinctCount == OverflowSlot)
            {
                _distinctCount++;
            }
            return slot;
        }

        slot = _distinctCount++;
        _driverIndexToSlot[key] = slot;
        return slot;
    }

    private static int NormalizeDriverIndex(int driverIndex) =>
        driverIndex switch
        {
            > DriverRegistry.OverflowIndex => DriverRegistry.OverflowIndex,
            < -1 => -1,
            _ => driverIndex,
        };

    private void ResetAccumulators(int count)
    {
        for (var index = 0; index < count; index++)
        {
            _accumulators[index].Reset();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _subscription.Dispose();
        await _windowPump.DisposeAsync().ConfigureAwait(false);
        _subject.OnCompleted();
    }
}

/// <summary>
/// Shared accumulator for a single driver within one aggregation window.
/// Fields and bucket thresholds are identical for DPC and ISR events.
/// </summary>
internal struct InterruptAccumulator
{
    public const int UnassignedDriverIndex = -1;

    public int DriverIndex;
    public double PeakUs;
    public double TotalUs;
    public long TimestampQpc;
    public long Count;
    public long Below250us;
    public long Between250And500us;
    public long Between500And999us;
    public long Above1000us;

    public void Apply(double microseconds, long timestampQpc)
    {
        if (microseconds > PeakUs)
        {
            PeakUs = microseconds;
        }

        TotalUs += microseconds;
        TimestampQpc = Math.Max(TimestampQpc, timestampQpc);
        Count++;

        switch (InterruptBuckets.Classify(microseconds))
        {
            case InterruptBucket.Below250Us:
                Below250us++;
                break;
            case InterruptBucket.Between250And500Us:
                Between250And500us++;
                break;
            case InterruptBucket.Between500And999Us:
                Between500And999us++;
                break;
            case InterruptBucket.Above1000Us:
                Above1000us++;
                break;
        }
    }

    public void Reset()
    {
        DriverIndex = UnassignedDriverIndex;
        PeakUs = 0D;
        TotalUs = 0D;
        TimestampQpc = 0L;
        Count = 0L;
        Below250us = 0L;
        Between250And500us = 0L;
        Between500And999us = 0L;
        Above1000us = 0L;
    }
}
