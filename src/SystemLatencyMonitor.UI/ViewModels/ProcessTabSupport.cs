using Bia.ValueBuffers;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class ProcessRowBinder<TRow, TSnapshot> : IDisposable
    where TRow : class
{
    private readonly Dictionary<int, TRow> _rowsByPid = new();
    private readonly Func<TRow> _rowFactory;
    private readonly Func<TSnapshot, int> _getSnapshotPid;
    private readonly Func<TRow, int> _getRowPid;
    private readonly Action<TRow, TSnapshot> _applySnapshot;
    private TRow[] _rowsByOrder = [];

    public ProcessRowBinder(
        Func<TRow> rowFactory,
        Func<TSnapshot, int> getSnapshotPid,
        Func<TRow, int> getRowPid,
        Action<TRow, TSnapshot> applySnapshot
    )
    {
        _rowFactory = rowFactory;
        _getSnapshotPid = getSnapshotPid;
        _getRowPid = getRowPid;
        _applySnapshot = applySnapshot;
    }

    public TRow[] Materialize(PooledReadOnlyList<TSnapshot> snapshots, out bool requiresRebind)
    {
        requiresRebind = HasRowOrderChanged(snapshots);
        var rows = requiresRebind ? new TRow[snapshots.Count] : _rowsByOrder;
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            var row = GetOrCreateRow(_getSnapshotPid(snapshot));
            _applySnapshot(row, snapshot);
            rows[index] = row;
        }

        if (requiresRebind)
        {
            _rowsByOrder = rows;
        }

        return rows;
    }

    public void Dispose()
    {
        _rowsByPid.Clear();
        _rowsByOrder = [];
    }

    private bool HasRowOrderChanged(IReadOnlyList<TSnapshot> snapshots)
    {
        if (_rowsByOrder.Length != snapshots.Count)
        {
            return true;
        }

        for (var index = 0; index < snapshots.Count; index++)
        {
            if (_getRowPid(_rowsByOrder[index]) != _getSnapshotPid(snapshots[index]))
            {
                return true;
            }
        }

        return false;
    }

    private TRow GetOrCreateRow(int pidValue)
    {
        if (_rowsByPid.TryGetValue(pidValue, out var row))
        {
            return row;
        }

        row = _rowFactory();
        _rowsByPid.Add(pidValue, row);
        return row;
    }
}

internal static class ProcessSelectionApplier
{
    public static void Apply<TRow, TSelectionState>(
        TSelectionState selection,
        ref bool applyingSelection,
        Func<TSelectionState, bool> hasSelection,
        Func<TSelectionState, TRow?> getSelectedRow,
        Func<TSelectionState, string> getHeadline,
        Func<TSelectionState, string> getDetails,
        Func<TRow?> getCurrentSelectedRow,
        Action<TRow?> setSelectedRow,
        Action<bool> setHasSelection,
        Action<string> setHeadline,
        Action<string> setDetails,
        string defaultHeadline,
        string defaultDetails
    )
        where TRow : class
    {
        if (!hasSelection(selection))
        {
            Clear(
                ref applyingSelection,
                setSelectedRow,
                setHasSelection,
                setHeadline,
                setDetails,
                defaultHeadline,
                defaultDetails
            );
            return;
        }

        var selectedRow = getSelectedRow(selection);
        if (selectedRow is not null && !ReferenceEquals(getCurrentSelectedRow(), selectedRow))
        {
            applyingSelection = true;
            try
            {
                setSelectedRow(selectedRow);
            }
            finally
            {
                applyingSelection = false;
            }
        }

        setHasSelection(true);
        setHeadline(getHeadline(selection));
        setDetails(getDetails(selection));
    }

    private static void Clear<TRow>(
        ref bool applyingSelection,
        Action<TRow?> setSelectedRow,
        Action<bool> setHasSelection,
        Action<string> setHeadline,
        Action<string> setDetails,
        string defaultHeadline,
        string defaultDetails
    )
        where TRow : class
    {
        applyingSelection = true;
        try
        {
            setSelectedRow(null);
        }
        finally
        {
            applyingSelection = false;
        }

        setHasSelection(false);
        setHeadline(defaultHeadline);
        setDetails(defaultDetails);
    }
}
