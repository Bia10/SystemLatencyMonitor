using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Kernel.Latency;

public interface IInterruptLatencySampler : IDisposable
{
    Observable<InterruptLatencySample> Samples { get; }
}
