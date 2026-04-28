using System.Diagnostics;
using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Symbols;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class IsrAggregatorTests
{
    [Test]
    public async Task Samples_EmitsSnapshotAfterWindow()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var raw = new Subject<RawIsrEvent>();
        await using var aggregator = new IsrAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var tcs = new TaskCompletionSource<IReadOnlyList<IsrSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        raw.OnNext(CreateRawIsrEvent(0UL, 100U, 0, 1L));
        raw.OnNext(CreateRawIsrEvent(0UL, 200U, 0, 2L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(1);
        await Assert.That(samples[0].IsrCount).IsEqualTo(2);
        await Assert.That(samples[0].HighestExecutionMicroseconds).IsGreaterThan(0D);
    }

    [Test]
    public async Task Samples_DoNotEmitBeforeFirstEvent()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var raw = new Subject<RawIsrEvent>();
        await using var aggregator = new IsrAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var entries = new List<IReadOnlyList<IsrSample>>();
        using var subscription = aggregator.Samples.Subscribe(entries.Add);

        await Task.Delay(150);

        await Assert.That(entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Samples_SplitsLatencyIntoFourRequestedBuckets()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var raw = new Subject<RawIsrEvent>();
        await using var aggregator = new IsrAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var tcs = new TaskCompletionSource<IReadOnlyList<IsrSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        raw.OnNext(CreateRawIsrEvent(0UL, 100D, 0, 1L));
        raw.OnNext(CreateRawIsrEvent(0UL, 300D, 0, 2L));
        raw.OnNext(CreateRawIsrEvent(0UL, 750D, 0, 3L));
        raw.OnNext(CreateRawIsrEvent(0UL, 1500D, 0, 4L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(1);
        await Assert.That(samples[0].IsrCountBelow250us).IsEqualTo(1);
        await Assert.That(samples[0].IsrCount250to500us).IsEqualTo(1);
        await Assert.That(samples[0].IsrCount500to999us).IsEqualTo(1);
        await Assert.That(samples[0].IsrCount1000usPlus).IsEqualTo(1);
    }

    [Test]
    public async Task Samples_SortsResultsByPeakDescending()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        var driverA = FindRegisteredDriverAddress(registry, 0);
        var driverB = FindRegisteredDriverAddress(registry, driverA.Index + 1);
        var raw = new Subject<RawIsrEvent>();
        await using var aggregator = new IsrAggregator(raw, resolver, TimeSpan.FromMilliseconds(50));

        var tcs = new TaskCompletionSource<IReadOnlyList<IsrSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        // Driver B gets a higher peak, A gets a lower one.
        raw.OnNext(CreateRawIsrEvent(driverA.Address, 100D, 0, 1L));
        raw.OnNext(CreateRawIsrEvent(driverB.Address, 500D, 0, 2L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(2);
        await Assert
            .That(samples[0].HighestExecutionMicroseconds)
            .IsGreaterThan(samples[1].HighestExecutionMicroseconds);
    }

    [Test]
    public async Task Samples_PublishesExplicitOverflowBucketWhenDistinctDriverCardinalityExceedsCapacity()
    {
        var raw = new Subject<RawIsrEvent>();
        await using var aggregator = new IsrAggregator(
            raw,
            new AddressResolver(static address => (int)address),
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<IsrSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        for (ulong driverIndex = 0; driverIndex < (ulong)DriverRegistry.MaxDrivers + 2UL; driverIndex++)
        {
            raw.OnNext(CreateRawIsrEvent(driverIndex, 120D, 0, (long)driverIndex + 1));
        }

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var overflow = samples.Single(sample => sample.DriverIndex == DriverRegistry.OverflowIndex);

        await Assert.That(overflow.IsrCount).IsEqualTo(2);
        await Assert.That(overflow.HighestExecutionMicroseconds).IsEqualTo(120D);
    }

    private static uint ToQpcTicks(double microseconds) =>
        (uint)Math.Max(1D, Math.Round(microseconds * Stopwatch.Frequency / 1_000_000D));

    private static RawIsrEvent CreateRawIsrEvent(
        ulong routineAddress,
        double microseconds,
        byte cpuIndex,
        long timestampQpc
    ) => new(routineAddress, ToQpcTicks(microseconds), cpuIndex, timestampQpc, microseconds);

    private static RawIsrEvent CreateRawIsrEvent(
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

    private static (int Index, ulong Address) FindRegisteredDriverAddress(DriverRegistry registry, int startIndex)
    {
        for (var index = startIndex; index < DriverRegistry.MaxDrivers; index++)
        {
            var info = registry.GetInfo(index);
            if (info.BaseAddress != 0UL && info.ImageSize != 0UL)
            {
                return (index, info.BaseAddress);
            }
        }

        throw new InvalidOperationException("Expected at least two registered kernel drivers.");
    }

    private sealed class AddressResolver(Func<ulong, int> resolve) : IDriverAddressResolver
    {
        public int Resolve(ulong address) => resolve(address);
    }
}
