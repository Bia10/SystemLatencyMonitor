using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public interface IDpcAggregator : IAsyncDisposable
{
    Observable<IReadOnlyList<DpcSample>> Samples { get; }
}
