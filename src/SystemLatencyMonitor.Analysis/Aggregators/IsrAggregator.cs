using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public sealed class IsrAggregator : IIsrAggregator
{
    private readonly InterruptAggregatorCore<RawIsrEvent, IsrSample> _core;

    public IsrAggregator(Observable<RawIsrEvent> rawEvents, IDriverAddressResolver resolver, TimeSpan window)
    {
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), window, "Aggregation window must be positive.");
        }

        _core = new InterruptAggregatorCore<RawIsrEvent, IsrSample>(
            rawEvents,
            resolver,
            window,
            static e => (e.RoutineAddress, e.DurationMicroseconds, e.TimestampQpc),
            static (acc, w) =>
                new IsrSample(
                    acc.DriverIndex,
                    acc.PeakUs,
                    acc.TotalUs / 1000D,
                    acc.TotalUs / (w.TotalMilliseconds * 1000D) * 100D,
                    acc.Count,
                    acc.Below250us,
                    acc.Between250And500us,
                    acc.Between500And999us,
                    acc.Above1000us
                ),
            ByPeakDescending.Instance
        );
    }

    public Observable<IReadOnlyList<IsrSample>> Samples => _core.Samples;

    public ValueTask DisposeAsync() => _core.DisposeAsync();

    private sealed class ByPeakDescending : IComparer<IsrSample>
    {
        public static readonly ByPeakDescending Instance = new();

        public int Compare(IsrSample left, IsrSample right) =>
            right.HighestExecutionMicroseconds.CompareTo(left.HighestExecutionMicroseconds);
    }
}
