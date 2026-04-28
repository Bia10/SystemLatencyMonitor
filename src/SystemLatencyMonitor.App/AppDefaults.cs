namespace SystemLatencyMonitor.App;

internal static class AppDefaults
{
    internal static readonly TimeSpan LiveAggregationWindow = TimeSpan.FromMilliseconds(250);
    internal static readonly TimeSpan ProcessSnapshotInterval = TimeSpan.FromMilliseconds(250);
}
