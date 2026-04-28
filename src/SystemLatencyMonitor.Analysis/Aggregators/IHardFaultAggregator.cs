using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public interface IHardFaultAggregator : IAsyncDisposable
{
    Observable<IReadOnlyList<ProcessHardFaultSample>> Samples { get; }
}
