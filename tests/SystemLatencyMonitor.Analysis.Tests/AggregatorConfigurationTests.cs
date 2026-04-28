using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Symbols;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class AggregatorConfigurationTests
{
    [Test]
    public async Task DpcAggregator_RejectsNonPositiveWindow()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        using var raw = new Subject<RawDpcEvent>();

        var thrown = RecordConstructorFailure(() => new DpcAggregator(raw, resolver, TimeSpan.Zero));

        await Assert.That(thrown).IsNotNull();
        await Assert.That(thrown!.ParamName).IsEqualTo("window");
    }

    [Test]
    public async Task IsrAggregator_RejectsNonPositiveWindow()
    {
        var registry = new DriverRegistry();
        var resolver = new DriverSymbolResolver(registry);
        using var raw = new Subject<RawIsrEvent>();

        var thrown = RecordConstructorFailure(() => new IsrAggregator(raw, resolver, TimeSpan.FromMilliseconds(-1)));

        await Assert.That(thrown).IsNotNull();
        await Assert.That(thrown!.ParamName).IsEqualTo("window");
    }

    [Test]
    public async Task HardFaultAggregator_RejectsNonPositiveWindow()
    {
        using var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();

        var thrown = RecordConstructorFailure(() =>
            new HardFaultAggregator(hardFaults, processSnapshots, TimeSpan.Zero)
        );

        await Assert.That(thrown).IsNotNull();
        await Assert.That(thrown!.ParamName).IsEqualTo("window");
    }

    private static ArgumentOutOfRangeException? RecordConstructorFailure(Action factory)
    {
        try
        {
            factory();
            return null;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return ex;
        }
    }
}
