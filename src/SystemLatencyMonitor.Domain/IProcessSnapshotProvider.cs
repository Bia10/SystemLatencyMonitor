using R3;

namespace SystemLatencyMonitor.Domain;

public interface IProcessSnapshotProvider
{
    Observable<Unit> SnapshotCompleted { get; }

    void CopyLatestSnapshotsTo(IDictionary<int, ProcessMemorySnapshot> target);
}
