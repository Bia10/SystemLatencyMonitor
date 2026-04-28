using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public interface IIsrAggregator : IAsyncDisposable
{
    Observable<IReadOnlyList<IsrSample>> Samples { get; }
}
