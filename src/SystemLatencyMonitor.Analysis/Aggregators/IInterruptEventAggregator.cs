using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public interface IInterruptEventAggregator : IDisposable
{
    Observable<InterruptEventSample> Samples { get; }
}
