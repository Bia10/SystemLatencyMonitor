using Bia.ValueBuffers;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class RecentInterruptEventRowStore : IDisposable
{
    private readonly InterruptEventRowViewModel[] _allRecentEventRows = CreateRowPool();
    private readonly InterruptEventRowViewModel[] _isrRecentEventRows = CreateRowPool();
    private readonly InterruptEventRowViewModel[] _dpcRecentEventRows = CreateRowPool();

    private PooledReadOnlyList<InterruptEventRowViewModel>? _activeAllRecentEventsLease;
    private PooledReadOnlyList<InterruptEventRowViewModel>? _activeIsrRecentEventsLease;
    private PooledReadOnlyList<InterruptEventRowViewModel>? _activeDpcRecentEventsLease;

    public void UpdateSources(
        PooledReadOnlyList<RecentInterruptEventSnapshot> allSnapshots,
        PooledReadOnlyList<RecentInterruptEventSnapshot> isrSnapshots,
        PooledReadOnlyList<RecentInterruptEventSnapshot> dpcSnapshots
    )
    {
        var allRows = Materialize(allSnapshots, _allRecentEventRows);
        var isrRows = Materialize(isrSnapshots, _isrRecentEventRows);
        var dpcRows = Materialize(dpcSnapshots, _dpcRecentEventRows);

        var previousAllRecentEventsLease = _activeAllRecentEventsLease;
        var previousIsrRecentEventsLease = _activeIsrRecentEventsLease;
        var previousDpcRecentEventsLease = _activeDpcRecentEventsLease;

        _activeAllRecentEventsLease = allRows;
        _activeIsrRecentEventsLease = isrRows;
        _activeDpcRecentEventsLease = dpcRows;

        previousAllRecentEventsLease?.Dispose();
        previousIsrRecentEventsLease?.Dispose();
        previousDpcRecentEventsLease?.Dispose();
    }

    public IReadOnlyList<InterruptEventRowViewModel>? GetSourceRows(RecentInterruptKindFilter filter) =>
        filter switch
        {
            RecentInterruptKindFilter.IsrOnly => _activeIsrRecentEventsLease,
            RecentInterruptKindFilter.DpcOnly => _activeDpcRecentEventsLease,
            _ => _activeAllRecentEventsLease,
        };

    public void Dispose()
    {
        _activeAllRecentEventsLease?.Dispose();
        _activeIsrRecentEventsLease?.Dispose();
        _activeDpcRecentEventsLease?.Dispose();

        _activeAllRecentEventsLease = null;
        _activeIsrRecentEventsLease = null;
        _activeDpcRecentEventsLease = null;
    }

    private static InterruptEventRowViewModel[] CreateRowPool()
    {
        var rows = new InterruptEventRowViewModel[InterruptStateProjector.RecentEventCapacity];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new InterruptEventRowViewModel();
        }

        return rows;
    }

    private static PooledReadOnlyList<InterruptEventRowViewModel> Materialize(
        PooledReadOnlyList<RecentInterruptEventSnapshot> snapshots,
        InterruptEventRowViewModel[] rowPool
    )
    {
        var rows = new PooledReadOnlyList<InterruptEventRowViewModel>(snapshots.Count);
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            var row = rowPool[snapshot.SlotIndex];
            row.Apply(snapshot);
            rows[index] = row;
        }

        return rows;
    }
}
