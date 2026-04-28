using System.Buffers;
using System.Runtime.CompilerServices;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// State-accumulation and snapshot-preparation service for process soft page-fault data.
/// Runs entirely on the chunk-emission thread; the owning <see cref="SoftFaultProcessTabViewModel"/>
/// applies the returned snapshots on the UI thread.
/// </summary>
internal sealed class ProcessSoftFaultProjector : IDisposable
{
    private const string EmptyRowsText = "Waiting for process-attributed soft page-fault activity.";
    private const string NonEmptyRowsText =
        "Rows persist after the first soft page fault. Recent faults/s rolls across the latest few aggregation windows while session totals keep accumulating by fault type.";

    private static readonly IComparer<SoftFaultProcessRowState> ProcessRowStateComparer =
        Comparer<SoftFaultProcessRowState>.Create(CompareProcessRowState);

    private readonly Dictionary<int, SoftFaultProcessRowState> _rowStatesByPid = new();
    private int[] _trackedPidScratch = Array.Empty<int>();
    private SoftFaultProcessRowState[] _sortedRowScratch = Array.Empty<SoftFaultProcessRowState>();

    public SoftFaultProcessRowsSnapshot AccumulateAndBuildSnapshot(IReadOnlyList<SessionProcessSoftFaultSample> samples)
    {
        var rowsChanged = false;
        var trackedPidCount = CopyTrackedPids();
        for (var index = 0; index < trackedPidCount; index++)
        {
            var pid = _trackedPidScratch[index];
            var state = _rowStatesByPid[pid];
            rowsChanged |= state.AdvanceWindow();
        }

        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            var fileName = FormatProcessName(sample);
            if (!_rowStatesByPid.TryGetValue(sample.Pid, out var state))
            {
                state = new SoftFaultProcessRowState(sample.Pid, fileName);
                _rowStatesByPid.Add(sample.Pid, state);
                rowsChanged = true;
            }

            rowsChanged |= state.ApplyWindow(sample, fileName);
        }

        if (!rowsChanged)
        {
            return SoftFaultProcessRowsSnapshot.NoChange;
        }

        var sortedRowCount = CopyRowStates();
        Array.Sort(_sortedRowScratch, 0, sortedRowCount, ProcessRowStateComparer);

        var rows = new PooledReadOnlyList<SoftFaultProcessRowSnapshot>(sortedRowCount);
        for (var index = 0; index < sortedRowCount; index++)
        {
            rows[index] = CreateSnapshot(_sortedRowScratch[index]);
        }

        return new SoftFaultProcessRowsSnapshot(rows, rows.Count == 0 ? EmptyRowsText : NonEmptyRowsText, true);
    }

    private int CopyTrackedPids()
    {
        EnsureCapacity(ref _trackedPidScratch, _rowStatesByPid.Count);
        var index = 0;
        foreach (var pid in _rowStatesByPid.Keys)
        {
            _trackedPidScratch[index++] = pid;
        }

        return index;
    }

    private int CopyRowStates()
    {
        EnsureCapacity(ref _sortedRowScratch, _rowStatesByPid.Count);
        var index = 0;
        foreach (var state in _rowStatesByPid.Values)
        {
            _sortedRowScratch[index++] = state;
        }

        return index;
    }

    private static string FormatProcessName(SessionProcessSoftFaultSample sample)
    {
        return string.IsNullOrWhiteSpace(sample.ProcessName)
            ? sample.Pid < 0
                ? "PID resolution failed"
                : $"PID {sample.Pid:N0}"
            : sample.ProcessName;
    }

    private static SoftFaultProcessRowSnapshot CreateSnapshot(SoftFaultProcessRowState state) =>
        new(
            state.Pid,
            state.FileName,
            state.Pid < 0 ? "-" : state.Pid.ToString("N0"),
            state.SessionSoftFaultCount.ToString("N0"),
            state.RecentFaultsPerSecond.ToString("N2"),
            state.TransitionFaultCount.ToString("N0"),
            state.DemandZeroFaultCount.ToString("N0"),
            state.CopyOnWriteFaultCount.ToString("N0"),
            state.GuardPageFaultCount.ToString("N0"),
            FormatMegabytes(state.WorkingSetBytes),
            FormatMegabytes(state.PrivateBytes),
            FormatMegabytes(state.PagefileBytes)
        );

    private static string FormatMegabytes(ulong bytes) => UiDriverFormatting.FormatMegabytes(bytes);

    private static int CompareProcessRowState(SoftFaultProcessRowState left, SoftFaultProcessRowState right)
    {
        var totalComparison = right.SessionSoftFaultCount.CompareTo(left.SessionSoftFaultCount);
        if (totalComparison != 0)
        {
            return totalComparison;
        }

        var demandZeroComparison = right.DemandZeroFaultCount.CompareTo(left.DemandZeroFaultCount);
        if (demandZeroComparison != 0)
        {
            return demandZeroComparison;
        }

        return right.TransitionFaultCount.CompareTo(left.TransitionFaultCount);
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

    public void Dispose()
    {
        ReturnScratch(ref _trackedPidScratch);
        ReturnScratch(ref _sortedRowScratch);
    }
}

internal sealed class SoftFaultProcessRowState
{
    private RecentFaultWindow _recentFaultWindows;
    private int _currentWindowSlotIndex = -1;
    private long _recentFaultCountTotal;
    private double _windowSeconds;

    public SoftFaultProcessRowState(int pid, string fileName)
    {
        Pid = pid;
        FileName = fileName;
    }

    public string FileName { get; private set; }

    public int Pid { get; }

    public long SessionSoftFaultCount { get; private set; }

    public double RecentFaultsPerSecond { get; private set; }

    public long TransitionFaultCount { get; private set; }

    public long DemandZeroFaultCount { get; private set; }

    public long CopyOnWriteFaultCount { get; private set; }

    public long GuardPageFaultCount { get; private set; }

    public ulong WorkingSetBytes { get; private set; }

    public ulong PrivateBytes { get; private set; }

    public ulong PagefileBytes { get; private set; }

    public bool AdvanceWindow()
    {
        var previousRecentFaultsPerSecond = QuantizeForDisplay(RecentFaultsPerSecond, 2);

        if (_windowSeconds <= 0D)
        {
            _currentWindowSlotIndex = -1;
            return false;
        }

        var wasFull = _recentFaultWindows.IsFull;
        _currentWindowSlotIndex = _recentFaultWindows.OpenNextWindow(out var overwrittenCount);
        if (wasFull)
        {
            _recentFaultCountTotal -= overwrittenCount;
        }

        UpdateRecentFaultRate();
        return previousRecentFaultsPerSecond != QuantizeForDisplay(RecentFaultsPerSecond, 2);
    }

    public bool ApplyWindow(SessionProcessSoftFaultSample sample, string fileName)
    {
        FileName = fileName;
        SessionSoftFaultCount += sample.SoftFaultCount;
        TransitionFaultCount += sample.TransitionFaultCount;
        DemandZeroFaultCount += sample.DemandZeroFaultCount;
        CopyOnWriteFaultCount += sample.CopyOnWriteFaultCount;
        GuardPageFaultCount += sample.GuardPageFaultCount;

        var derivedWindowSeconds =
            sample.SoftFaultCount > 0 && sample.FaultsPerSecond > 0D
                ? sample.SoftFaultCount / sample.FaultsPerSecond
                : 0D;
        if (derivedWindowSeconds > 0D)
        {
            _windowSeconds = derivedWindowSeconds;
        }

        if (_currentWindowSlotIndex < 0)
        {
            AdvanceWindow();
        }

        if (_currentWindowSlotIndex >= 0)
        {
            var priorWindowCount = _recentFaultWindows.Replace(_currentWindowSlotIndex, sample.SoftFaultCount);
            _recentFaultCountTotal += sample.SoftFaultCount - priorWindowCount;
            UpdateRecentFaultRate();
        }
        else
        {
            RecentFaultsPerSecond = sample.FaultsPerSecond;
        }

        WorkingSetBytes = sample.WorkingSetBytes;
        PrivateBytes = sample.PrivateBytes;
        PagefileBytes = sample.PagefileUsageBytes;
        return true;
    }

    private void UpdateRecentFaultRate()
    {
        RecentFaultsPerSecond =
            _windowSeconds <= 0D || _recentFaultWindows.Count == 0
                ? 0D
                : _recentFaultCountTotal / (_recentFaultWindows.Count * _windowSeconds);
    }

    private static double QuantizeForDisplay(double value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
