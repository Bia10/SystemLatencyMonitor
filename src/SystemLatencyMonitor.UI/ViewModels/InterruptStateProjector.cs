using System.Buffers;
using System.Runtime.CompilerServices;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Accumulates per-driver DPC/ISR state and a rolling recent-event ring, then produces a
/// <see cref="DriverGridSnapshot" /> ready for UI-thread consumption. Runs entirely on the
/// chunk-emission thread; never accessed from the UI thread.
/// </summary>
public sealed class InterruptStateProjector : IDisposable
{
    public const int RecentEventCapacity = 192;

    private static readonly IComparer<DpcDriverRowState> DpcRowStateComparer = Comparer<DpcDriverRowState>.Create(
        CompareDpcRowState
    );
    private static readonly IComparer<IsrDriverRowState> IsrRowStateComparer = Comparer<IsrDriverRowState>.Create(
        CompareIsrRowState
    );

    private readonly Dictionary<string, DpcDriverRowState> _dpcRowStatesByDriver = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IsrDriverRowState> _isrRowStatesByDriver = new(StringComparer.Ordinal);
    private readonly RecentInterruptEvent[] _allRecentEventRing = new RecentInterruptEvent[RecentEventCapacity];
    private readonly RecentInterruptEvent[] _isrRecentEventRing = new RecentInterruptEvent[RecentEventCapacity];
    private readonly RecentInterruptEvent[] _dpcRecentEventRing = new RecentInterruptEvent[RecentEventCapacity];
    private DpcDriverRowState[] _dpcStateScratch = Array.Empty<DpcDriverRowState>();
    private IsrDriverRowState[] _isrStateScratch = Array.Empty<IsrDriverRowState>();

    private double _totalDpcDurationMicroseconds;
    private double _totalIsrDurationMicroseconds;
    private long _nextRecentEventSequence;
    private int _allRecentEventCount;
    private int _allRecentEventWriteIndex;
    private int _isrRecentEventCount;
    private int _isrRecentEventWriteIndex;
    private int _dpcRecentEventCount;
    private int _dpcRecentEventWriteIndex;

    internal DriverGridSnapshot AccumulateAndBuildSnapshot(SessionInterruptEvent[] chunk)
    {
        var dpcStateChanged = false;
        var isrStateChanged = false;

        for (var i = 0; i < chunk.Length; i++)
        {
            var sample = chunk[i];
            var metadata = GetDriverMetadataDisplay(sample.Driver);
            var driverIdentity = sample.Driver.Identity;

            switch (sample.Kind)
            {
                case SessionInterruptKind.Dpc:
                    _totalDpcDurationMicroseconds += sample.DurationMicroseconds;
                    if (!_dpcRowStatesByDriver.TryGetValue(driverIdentity, out var dpcState))
                    {
                        dpcState = new DpcDriverRowState(driverIdentity);
                    }
                    dpcState.ApplyEvent(sample, metadata);
                    _dpcRowStatesByDriver[driverIdentity] = dpcState;
                    dpcStateChanged = true;
                    break;

                case SessionInterruptKind.Isr:
                    _totalIsrDurationMicroseconds += sample.DurationMicroseconds;
                    if (!_isrRowStatesByDriver.TryGetValue(driverIdentity, out var isrState))
                    {
                        isrState = new IsrDriverRowState(driverIdentity);
                    }
                    isrState.ApplyEvent(sample, metadata);
                    _isrRowStatesByDriver[driverIdentity] = isrState;
                    isrStateChanged = true;
                    break;
            }

            AppendRecentEvent(sample);
        }

        PooledReadOnlyList<InterruptRowSnapshot>? dpcRows = null;
        if (dpcStateChanged)
        {
            var dpcStateCount = CopyStates(_dpcRowStatesByDriver, ref _dpcStateScratch);
            dpcRows = CreateDpcSnapshots(_dpcStateScratch, dpcStateCount, _totalDpcDurationMicroseconds);
        }

        PooledReadOnlyList<InterruptRowSnapshot>? isrRows = null;
        if (isrStateChanged)
        {
            var isrStateCount = CopyStates(_isrRowStatesByDriver, ref _isrStateScratch);
            isrRows = CreateIsrSnapshots(_isrStateScratch, isrStateCount, _totalIsrDurationMicroseconds);
        }

        var allRecentRows = CreateRecentRows(_allRecentEventRing, _allRecentEventCount, _allRecentEventWriteIndex);
        var isrRecentRows = CreateRecentRows(_isrRecentEventRing, _isrRecentEventCount, _isrRecentEventWriteIndex);
        var dpcRecentRows = CreateRecentRows(_dpcRecentEventRing, _dpcRecentEventCount, _dpcRecentEventWriteIndex);

        return new DriverGridSnapshot(dpcRows, isrRows, allRecentRows, isrRecentRows, dpcRecentRows);
    }

    public void Dispose()
    {
        ReturnScratch(ref _dpcStateScratch);
        ReturnScratch(ref _isrStateScratch);
    }

    private void AppendRecentEvent(SessionInterruptEvent sample)
    {
        var sequenceId = unchecked(++_nextRecentEventSequence);

        AppendRecentEvent(
            _allRecentEventRing,
            ref _allRecentEventWriteIndex,
            ref _allRecentEventCount,
            sequenceId,
            sample
        );

        switch (sample.Kind)
        {
            case SessionInterruptKind.Isr:
                AppendRecentEvent(
                    _isrRecentEventRing,
                    ref _isrRecentEventWriteIndex,
                    ref _isrRecentEventCount,
                    sequenceId,
                    sample
                );
                break;

            case SessionInterruptKind.Dpc:
                AppendRecentEvent(
                    _dpcRecentEventRing,
                    ref _dpcRecentEventWriteIndex,
                    ref _dpcRecentEventCount,
                    sequenceId,
                    sample
                );
                break;
        }
    }

    private static void AppendRecentEvent(
        RecentInterruptEvent[] ring,
        ref int writeIndex,
        ref int count,
        long sequenceId,
        SessionInterruptEvent sample
    )
    {
        ring[writeIndex] = new RecentInterruptEvent(sequenceId, writeIndex, sample);
        writeIndex++;
        if (writeIndex == ring.Length)
        {
            writeIndex = 0;
        }

        if (count < ring.Length)
        {
            count++;
        }
    }

    private static RecentInterruptEvent GetRecentEventFromNewestOffset(
        RecentInterruptEvent[] ring,
        int writeIndex,
        int offset
    )
    {
        var ringIndex = writeIndex - 1 - offset;
        if (ringIndex < 0)
        {
            ringIndex += ring.Length;
        }

        return ring[ringIndex];
    }

    private static PooledReadOnlyList<RecentInterruptEventSnapshot> CreateRecentRows(
        RecentInterruptEvent[] ring,
        int recentEventCount,
        int recentEventWriteIndex
    )
    {
        var recentRows = new PooledReadOnlyList<RecentInterruptEventSnapshot>(recentEventCount);
        for (var index = 0; index < recentEventCount; index++)
        {
            recentRows[index] = CreateRowSnapshot(GetRecentEventFromNewestOffset(ring, recentEventWriteIndex, index));
        }

        return recentRows;
    }

    private static PooledReadOnlyList<InterruptRowSnapshot> CreateDpcSnapshots(
        DpcDriverRowState[] states,
        int stateCount,
        double totalDpcDurationMicroseconds
    )
    {
        Array.Sort(states, 0, stateCount, DpcRowStateComparer);

        var rows = new PooledReadOnlyList<InterruptRowSnapshot>(stateCount);
        for (var index = 0; index < stateCount; index++)
        {
            rows[index] = states[index].ToSnapshot(totalDpcDurationMicroseconds);
        }

        return rows;
    }

    private static PooledReadOnlyList<InterruptRowSnapshot> CreateIsrSnapshots(
        IsrDriverRowState[] states,
        int stateCount,
        double totalIsrDurationMicroseconds
    )
    {
        Array.Sort(states, 0, stateCount, IsrRowStateComparer);

        var rows = new PooledReadOnlyList<InterruptRowSnapshot>(stateCount);
        for (var index = 0; index < stateCount; index++)
        {
            rows[index] = states[index].ToSnapshot(totalIsrDurationMicroseconds);
        }

        return rows;
    }

    private static int CopyStates(Dictionary<string, DpcDriverRowState> statesByDriver, ref DpcDriverRowState[] scratch)
    {
        EnsureCapacity(ref scratch, statesByDriver.Count);
        var index = 0;
        foreach (var state in statesByDriver.Values)
        {
            scratch[index++] = state;
        }

        return index;
    }

    private static int CopyStates(Dictionary<string, IsrDriverRowState> statesByDriver, ref IsrDriverRowState[] scratch)
    {
        EnsureCapacity(ref scratch, statesByDriver.Count);
        var index = 0;
        foreach (var state in statesByDriver.Values)
        {
            scratch[index++] = state;
        }

        return index;
    }

    private static RecentInterruptEventSnapshot CreateRowSnapshot(RecentInterruptEvent recentEvent)
    {
        var sample = recentEvent.Sample;
        var driverName = CreateDriverName(sample.Driver);
        var kindText = sample.Kind == SessionInterruptKind.Dpc ? "DPC" : "ISR";
        return new RecentInterruptEventSnapshot(
            recentEvent.SlotIndex,
            recentEvent.SequenceId,
            kindText,
            driverName,
            sample.CpuIndex.ToString(),
            sample.DurationMicroseconds.ToString("N3"),
            UiDriverFormatting.FormatHexAddress(sample.RoutineAddress),
            sample.TimestampQpc.ToString("N0"),
            sample,
            sample.Driver
        );
    }

    private static DriverMetadataDisplay GetDriverMetadataDisplay(SessionDriverInfo driverInfo) =>
        new(
            CreateDriverName(driverInfo),
            UiDriverFormatting.FormatGridValue(driverInfo.Description),
            UiDriverFormatting.FormatGridValue(driverInfo.CompanyName),
            UiDriverFormatting.FormatGridValue(driverInfo.ProductVersion),
            UiDriverFormatting.FormatImageRange(driverInfo),
            UiDriverFormatting.FormatImageSizeKb(driverInfo),
            UiDriverFormatting.FormatGridValue(driverInfo.FullPath)
        );

    private static string CreateDriverName(SessionDriverInfo driverInfo) =>
        string.IsNullOrWhiteSpace(driverInfo.Name) ? "unknown" : driverInfo.Name;

    private static int CompareDpcRowState(DpcDriverRowState left, DpcDriverRowState right)
    {
        var totalComparison = right.SessionTotalMicroseconds.CompareTo(left.SessionTotalMicroseconds);
        if (totalComparison != 0)
        {
            return totalComparison;
        }

        var peakComparison = right.SessionPeakMicroseconds.CompareTo(left.SessionPeakMicroseconds);
        if (peakComparison != 0)
        {
            return peakComparison;
        }

        return right.SessionEventCount.CompareTo(left.SessionEventCount);
    }

    private static int CompareIsrRowState(IsrDriverRowState left, IsrDriverRowState right)
    {
        var totalComparison = right.SessionTotalMicroseconds.CompareTo(left.SessionTotalMicroseconds);
        if (totalComparison != 0)
        {
            return totalComparison;
        }

        var peakComparison = right.SessionPeakMicroseconds.CompareTo(left.SessionPeakMicroseconds);
        if (peakComparison != 0)
        {
            return peakComparison;
        }

        return right.SessionEventCount.CompareTo(left.SessionEventCount);
    }

    private static void EnsureCapacity<T>(ref T[] scratch, int capacity)
    {
        if (scratch.Length >= capacity)
        {
            return;
        }

        var replacement = ArrayPool<T>.Shared.Rent(capacity);
        ReturnScratch(ref scratch);
        scratch = replacement;
    }

    private static void ReturnScratch<T>(ref T[] scratch)
    {
        if (scratch.Length == 0)
        {
            return;
        }

        ArrayPool<T>.Shared.Return(scratch, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        scratch = Array.Empty<T>();
    }
}
