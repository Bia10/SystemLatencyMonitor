using Bia.ValueBuffers;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class InterruptDriverRowBinder<TRow> : IDisposable
    where TRow : InterruptRowViewModelBase<InterruptRowSnapshot>
{
    private readonly Dictionary<string, TRow> _rowsByDriver = new(StringComparer.Ordinal);
    private readonly Func<TRow> _rowFactory;
    private readonly Action<TRow, InterruptRowSnapshot> _applySnapshot;
    private TRow[] _rowsByOrder = Array.Empty<TRow>();

    public InterruptDriverRowBinder(Func<TRow> rowFactory, Action<TRow, InterruptRowSnapshot> applySnapshot)
    {
        _rowFactory = rowFactory;
        _applySnapshot = applySnapshot;
    }

    public TRow[] Materialize(PooledReadOnlyList<InterruptRowSnapshot> snapshots, out bool requiresRebind)
    {
        requiresRebind = HasRowOrderChanged(_rowsByOrder, snapshots);
        var rows = requiresRebind ? new TRow[snapshots.Count] : _rowsByOrder;
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            var row = GetOrCreateRow(snapshot.DriverIdentity);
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
        _rowsByDriver.Clear();
        _rowsByOrder = Array.Empty<TRow>();
    }

    private TRow GetOrCreateRow(string driverIdentity)
    {
        if (_rowsByDriver.TryGetValue(driverIdentity, out var row))
        {
            return row;
        }

        row = _rowFactory();
        _rowsByDriver.Add(driverIdentity, row);
        return row;
    }

    private static bool HasRowOrderChanged(
        IReadOnlyList<TRow> rowsByOrder,
        IReadOnlyList<InterruptRowSnapshot> snapshots
    )
    {
        if (rowsByOrder.Count != snapshots.Count)
        {
            return true;
        }

        for (var index = 0; index < snapshots.Count; index++)
        {
            if (rowsByOrder[index].DriverIdentity != snapshots[index].DriverIdentity)
            {
                return true;
            }
        }

        return false;
    }
}
