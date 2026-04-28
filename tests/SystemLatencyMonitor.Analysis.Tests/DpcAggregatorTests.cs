using System.Diagnostics;
using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Symbols;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class DpcAggregatorTests
{
    [Test]
    public async Task Samples_EmitsSnapshotAfterWindow()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var raw = new Subject<RawDpcEvent>();
        await using var aggregator = new DpcAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var tcs = new TaskCompletionSource<IReadOnlyList<DpcSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        raw.OnNext(CreateRawDpcEvent(0UL, 100U, 0, 1L));
        raw.OnNext(CreateRawDpcEvent(0UL, 200U, 0, 2L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(1);
        await Assert.That(samples[0].DpcCount).IsEqualTo(2);
        await Assert.That(samples[0].HighestExecutionMicroseconds).IsGreaterThan(0D);
        await Assert.That(samples[0].TimestampQpc).IsEqualTo(2L);
    }

    [Test]
    public async Task Samples_DoNotEmitBeforeFirstEvent()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var raw = new Subject<RawDpcEvent>();
        await using var aggregator = new DpcAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var entries = new List<IReadOnlyList<DpcSample>>();
        using var subscription = aggregator.Samples.Subscribe(entries.Add);

        await Task.Delay(150);

        await Assert.That(entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Samples_SplitsLatencyIntoFourRequestedBuckets()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var raw = new Subject<RawDpcEvent>();
        await using var aggregator = new DpcAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var tcs = new TaskCompletionSource<IReadOnlyList<DpcSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        raw.OnNext(CreateRawDpcEvent(0UL, 100D, 0, 1L));
        raw.OnNext(CreateRawDpcEvent(0UL, 300D, 0, 2L));
        raw.OnNext(CreateRawDpcEvent(0UL, 750D, 0, 3L));
        raw.OnNext(CreateRawDpcEvent(0UL, 1500D, 0, 4L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(1);
        await Assert.That(samples[0].DpcCountBelow250us).IsEqualTo(1);
        await Assert.That(samples[0].DpcCount250to500us).IsEqualTo(1);
        await Assert.That(samples[0].DpcCount500to999us).IsEqualTo(1);
        await Assert.That(samples[0].DpcCount1000usPlus).IsEqualTo(1);
    }

    [Test]
    public async Task Samples_PublishesExplicitOverflowBucketWhenDistinctDriverCardinalityExceedsCapacity()
    {
        var raw = new Subject<RawDpcEvent>();
        await using var aggregator = new DpcAggregator(
            raw,
            new AddressResolver(static address => (int)address),
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<DpcSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        for (ulong driverIndex = 0; driverIndex < (ulong)DriverRegistry.MaxDrivers + 3UL; driverIndex++)
        {
            raw.OnNext(CreateRawDpcEvent(driverIndex, 100D, 0, (long)driverIndex + 1));
        }

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var overflow = samples.Single(sample => sample.DriverIndex == DriverRegistry.OverflowIndex);

        await Assert.That(overflow.DpcCount).IsEqualTo(3);
        await Assert.That(overflow.HighestExecutionMicroseconds).IsEqualTo(100D);
    }

    private static uint ToQpcTicks(double microseconds) =>
        (uint)Math.Max(1D, Math.Round(microseconds * Stopwatch.Frequency / 1_000_000D));

    private static RawDpcEvent CreateRawDpcEvent(
        ulong routineAddress,
        double microseconds,
        byte cpuIndex,
        long timestampQpc
    ) => new(routineAddress, ToQpcTicks(microseconds), cpuIndex, timestampQpc, microseconds);

    private static RawDpcEvent CreateRawDpcEvent(
        ulong routineAddress,
        uint elapsedQpcTicks,
        byte cpuIndex,
        long timestampQpc
    ) =>
        new(
            routineAddress,
            elapsedQpcTicks,
            cpuIndex,
            timestampQpc,
            elapsedQpcTicks * 1_000_000D / Stopwatch.Frequency
        );

    private sealed class AddressResolver(Func<ulong, int> resolve) : IDriverAddressResolver
    {
        public int Resolve(ulong address) => resolve(address);
    }
}
