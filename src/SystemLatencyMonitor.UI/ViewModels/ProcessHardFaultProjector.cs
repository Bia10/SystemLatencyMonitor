using System.Buffers;
using System.Runtime.CompilerServices;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// State-accumulation and snapshot-preparation service for process hard-fault data.
/// Owns the per-PID row state, window-advancement logic, sorting, and snapshot creation.
/// Runs entirely on the chunk-emission thread; the owning <see cref="HardFaultProcessTabViewModel"/>
/// is responsible for applying the returned snapshots on the UI thread.
/// </summary>
internal sealed class ProcessHardFaultProjector : IDisposable
{
    private const string EmptyRowsText = "Waiting for process-attributed hard-fault activity.";
    private const string NonEmptyRowsText =
        "Rows persist after the first hard fault. Recent faults/s rolls across the latest few aggregation windows while latest active-window overhead stays pinned until newer hard-fault activity arrives.";

    private static readonly IComparer<ProcessRowState> ProcessRowStateComparer = Comparer<ProcessRowState>.Create(
        CompareProcessRowState
    );

    private readonly Dictionary<int, ProcessRowState> _rowStatesByPid = new();
    private readonly System.Diagnostics.Stopwatch _sessionStopwatch = System.Diagnostics.Stopwatch.StartNew();

    private int[] _trackedPidScratch = Array.Empty<int>();
    private ProcessRowState[] _sortedRowScratch = Array.Empty<ProcessRowState>();

    /// <summary>
    /// Advances existing row windows, merges new samples, sorts by stall time, and returns
    /// an immutable pooled snapshot suitable for applying on the UI thread.
    /// </summary>
    public ProcessRowsSnapshot AccumulateAndBuildSnapshot(IReadOnlyList<SessionProcessHardFaultSample> samples)
    {
        var rowsChanged = false;
        var sessionElapsedMilliseconds = _sessionStopwatch.Elapsed.TotalMilliseconds;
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
                state = new ProcessRowState(sample.Pid, fileName);
                _rowStatesByPid.Add(sample.Pid, state);
                rowsChanged = true;
            }

            rowsChanged |= state.ApplyWindow(sample, fileName);
            rowsChanged |= state.UpdateSessionOverhead(sessionElapsedMilliseconds);
        }

        if (!rowsChanged)
        {
            return ProcessRowsSnapshot.NoChange;
        }

        var sortedRowCount = CopyRowStates();
        Array.Sort(_sortedRowScratch, 0, sortedRowCount, ProcessRowStateComparer);

        var rows = new PooledReadOnlyList<ProcessRowSnapshot>(sortedRowCount);
        for (var index = 0; index < sortedRowCount; index++)
        {
            rows[index] = CreateSnapshot(_sortedRowScratch[index]);
        }

        return new ProcessRowsSnapshot(rows, rows.Count == 0 ? EmptyRowsText : NonEmptyRowsText, true);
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

    private static string FormatProcessName(SessionProcessHardFaultSample sample)
    {
        return string.IsNullOrWhiteSpace(sample.ProcessName)
            ? sample.Pid < 0
                ? "PID resolution failed"
                : $"PID {sample.Pid:N0}"
            : sample.ProcessName;
    }

    private static ProcessRowSnapshot CreateSnapshot(ProcessRowState state) =>
        new(
            state.Pid,
            state.FileName,
            state.Pid < 0 ? "-" : state.Pid.ToString("N0"),
            state.SessionHardFaultCount.ToString("N0"),
            state.RecentFaultsPerSecond.ToString("N2"),
            state.SessionTotalStallMilliseconds.ToString("N3"),
            state.AverageStallMilliseconds.ToString("N3"),
            state.PeakStallMilliseconds.ToString("N3"),
            FormatMegabytes(state.SessionReadBytes),
            state.CurrentStallSharePercent.ToString("N2"),
            state.CurrentWindowOverheadPercent.ToString("N3"),
            state.SessionOverheadPercent.ToString("N3"),
            FormatMegabytes(state.WorkingSetBytes),
            FormatMegabytes(state.PrivateBytes),
            FormatMegabytes(state.PagefileBytes),
            state.LatestFileName ?? string.Empty
        );

    private static string FormatMegabytes(ulong bytes) => UiDriverFormatting.FormatMegabytes(bytes);

    private static int CompareProcessRowState(ProcessRowState left, ProcessRowState right)
    {
        var stallComparison = right.SessionTotalStallMilliseconds.CompareTo(left.SessionTotalStallMilliseconds);
        if (stallComparison != 0)
        {
            return stallComparison;
        }

        var peakComparison = right.PeakStallMilliseconds.CompareTo(left.PeakStallMilliseconds);
        if (peakComparison != 0)
        {
            return peakComparison;
        }

        return right.SessionHardFaultCount.CompareTo(left.SessionHardFaultCount);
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
