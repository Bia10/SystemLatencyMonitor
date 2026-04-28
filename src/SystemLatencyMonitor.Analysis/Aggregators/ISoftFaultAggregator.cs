using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public interface ISoftFaultAggregator : IAsyncDisposable
{
    Observable<IReadOnlyList<ProcessSoftFaultSample>> Samples { get; }
}
