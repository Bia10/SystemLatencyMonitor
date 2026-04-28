namespace SystemLatencyMonitor.App.Services;

internal interface ISessionMemoryPolicy
{
    IDisposable TryEnter();
}

internal sealed class NoGcSessionMemoryPolicy : ISessionMemoryPolicy
{
    // Tightened from 64 MB to 16 MB after eliminating per-tick array allocations
    // (ProcessSnapshotCollector) and per-event delegate allocations (KernelEtwSession). With those
    // hot-path allocations removed, ongoing managed allocation during a session is dominated by
    // one-time async-state-machine and Subject<T> objects, so a smaller budget suffices and helps
    // surface regressions earlier. Increase if a real workload trips EndNoGCRegion.
    private const long NoGcRegionBudgetBytes = 16L * 1024L * 1024L;

    public IDisposable TryEnter()
    {
        try
        {
            return new NoGcSessionMemoryLease(
                GC.TryStartNoGCRegion(NoGcRegionBudgetBytes, disallowFullBlockingGC: false)
            );
        }
        catch (InvalidOperationException)
        {
            return NoGcSessionMemoryLease.Inactive;
        }
    }

    private sealed class NoGcSessionMemoryLease(bool active) : IDisposable
    {
        internal static readonly IDisposable Inactive = new NoGcSessionMemoryLease(active: false);

        private bool _active = active;

        public void Dispose()
        {
            if (!_active)
            {
                return;
            }

            _active = false;
            try
            {
                GC.EndNoGCRegion();
            }
            catch (InvalidOperationException)
            {
                // The runtime can leave no-GC mode automatically if the budget is exhausted.
            }
        }
    }
}
