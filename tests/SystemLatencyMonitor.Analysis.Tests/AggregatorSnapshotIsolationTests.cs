using System.Diagnostics;
using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Symbols;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class AggregatorSnapshotIsolationTests
{
    [Test]
    public async Task DpcAggregator_KeepsPublishedSnapshotsStableAcrossWindows()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        using var raw = new Subject<RawDpcEvent>();
        await using var aggregator = new DpcAggregator(raw, resolver, TimeSpan.FromMilliseconds(30));

        using var subscription = new SnapshotCollector<DpcSample>(aggregator.Samples);

        raw.OnNext(CreateRawDpcEvent(0UL, 100D, 0, 1L));
        var first = await subscription.WaitForSnapshotAsync(1);

        raw.OnNext(CreateRawDpcEvent(0UL, 300D, 0, 2L));
        var second = await subscription.WaitForSnapshotAsync(2);

        await Assert.That(first[0].HighestExecutionMicroseconds).IsGreaterThan(99D);
        await Assert.That(first[0].HighestExecutionMicroseconds).IsLessThan(101D);
        await Assert.That(second[0].HighestExecutionMicroseconds).IsGreaterThan(299D);
        await Assert.That(second[0].HighestExecutionMicroseconds).IsLessThan(301D);
    }

    [Test]
    public async Task IsrAggregator_KeepsPublishedSnapshotsStableAcrossWindows()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        using var raw = new Subject<RawIsrEvent>();
        await using var aggregator = new IsrAggregator(raw, resolver, TimeSpan.FromMilliseconds(30));

        using var subscription = new SnapshotCollector<IsrSample>(aggregator.Samples);

        raw.OnNext(CreateRawIsrEvent(0UL, 80D, 0, 1L));
        var first = await subscription.WaitForSnapshotAsync(1);

        raw.OnNext(CreateRawIsrEvent(0UL, 200D, 0, 2L));
        var second = await subscription.WaitForSnapshotAsync(2);

        await Assert.That(first[0].HighestExecutionMicroseconds).IsGreaterThan(79D);
        await Assert.That(first[0].HighestExecutionMicroseconds).IsLessThan(81D);
        await Assert.That(second[0].HighestExecutionMicroseconds).IsGreaterThan(199D);
        await Assert.That(second[0].HighestExecutionMicroseconds).IsLessThan(201D);
    }

    [Test]
    public async Task HardFaultAggregator_KeepsPublishedSnapshotsStableAcrossWindows()
    {
        using var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new HardFaultAggregator(
            hardFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(30)
        );

        using var subscription = new SnapshotCollector<ProcessHardFaultSample>(aggregator.Samples);

        hardFaults.OnNext(new RawHardFaultEvent(42U, 10U, 2.5D, 0UL, 0UL, 0UL, 4096U, 1L));
        var first = await subscription.WaitForSnapshotAsync(1);

        hardFaults.OnNext(new RawHardFaultEvent(42U, 10U, 7.5D, 0UL, 0UL, 0UL, 8192U, 2L));
        var second = await subscription.WaitForSnapshotAsync(2);

        await Assert.That(first[0].TotalStallMilliseconds).IsEqualTo(2.5D);
        await Assert.That(second[0].TotalStallMilliseconds).IsEqualTo(7.5D);
    }

    private static uint ToQpcTicks(double microseconds) =>
        (uint)Math.Max(1D, Math.Round(microseconds * Stopwatch.Frequency / 1_000_000D));

    private static RawDpcEvent CreateRawDpcEvent(
        ulong routineAddress,
        double microseconds,
        byte cpuIndex,
        long timestampQpc
    ) => new(routineAddress, ToQpcTicks(microseconds), cpuIndex, timestampQpc, microseconds);

    private static RawIsrEvent CreateRawIsrEvent(
        ulong routineAddress,
        double microseconds,
        byte cpuIndex,
        long timestampQpc
    ) => new(routineAddress, ToQpcTicks(microseconds), cpuIndex, timestampQpc, microseconds);

    private sealed class SnapshotCollector<T> : IDisposable
    {
        private readonly List<IReadOnlyList<T>> _snapshots = [];
        private readonly IDisposable _subscription;

        public SnapshotCollector(Observable<IReadOnlyList<T>> source)
        {
            _subscription = source.Subscribe(snapshot =>
            {
                if (snapshot.Count > 0)
                {
                    _snapshots.Add(snapshot);
                }
            });
        }

        public async Task<IReadOnlyList<T>> WaitForSnapshotAsync(int count)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (_snapshots.Count < count)
            {
                if (DateTime.UtcNow >= timeout)
                {
                    throw new TimeoutException($"Timed out waiting for snapshot {count}.");
                }

                await Task.Delay(10);
            }

            return _snapshots[count - 1];
        }

        public async Task<IReadOnlyList<T>> WaitForSnapshotAsync(Func<IReadOnlyList<T>, bool> predicate)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (true)
            {
                for (var index = 0; index < _snapshots.Count; index++)
                {
                    var snapshot = _snapshots[index];
                    if (predicate(snapshot))
                    {
                        return snapshot;
                    }
                }

                if (DateTime.UtcNow >= timeout)
                {
                    throw new TimeoutException("Timed out waiting for a matching snapshot.");
                }

                await Task.Delay(10);
            }
        }

        public void Dispose() => _subscription.Dispose();
    }
}
