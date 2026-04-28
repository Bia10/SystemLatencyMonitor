namespace SystemLatencyMonitor.Kernel.PageFaults;

public interface IProcessSnapshotRunner : IAsyncDisposable
{
    Task RunAsync(CancellationToken cancellationToken);
}
