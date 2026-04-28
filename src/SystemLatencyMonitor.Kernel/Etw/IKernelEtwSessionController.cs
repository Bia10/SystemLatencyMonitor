namespace SystemLatencyMonitor.Kernel.Etw;

public interface IKernelEtwSessionController : IAsyncDisposable
{
    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken = default);
}
