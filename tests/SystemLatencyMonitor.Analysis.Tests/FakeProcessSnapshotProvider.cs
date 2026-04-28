using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Tests;

internal sealed class FakeProcessSnapshotProvider : IProcessSnapshotProvider
{
    private readonly Subject<Unit> _updates = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _snapshots = new();

    public Observable<Unit> SnapshotCompleted => _updates;

    public void SetSnapshots(ReadOnlySpan<ProcessMemorySnapshot> snapshots)
    {
        _snapshots.Clear();
        for (var index = 0; index < snapshots.Length; index++)
        {
            var snapshot = snapshots[index];
            _snapshots[snapshot.Pid] = snapshot;
        }

        _updates.OnNext(default);
    }

    public void CopyLatestSnapshotsTo(IDictionary<int, ProcessMemorySnapshot> target)
    {
        target.Clear();
        foreach (var pair in _snapshots)
        {
            target[pair.Key] = pair.Value;
        }
    }
}
