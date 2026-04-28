using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class SoftFaultAggregatorTests
{
    [Test]
    public async Task Samples_EmitPerProcessSoftFaultCategoryTotals()
    {
        var softFaults = new Subject<RawSoftPageFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new SoftFaultAggregator(
            softFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<ProcessSoftFaultSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count > 0)
            {
                tcs.TrySetResult(samples);
            }
        });

        processSnapshots.SetSnapshots([
            new ProcessMemorySnapshot(42, 7, 128UL * 1024 * 1024, 32UL * 1024 * 1024, 64UL * 1024 * 1024),
            new ProcessMemorySnapshot(84, 9, 256UL * 1024 * 1024, 48UL * 1024 * 1024, 96UL * 1024 * 1024),
        ]);

        softFaults.OnNext(new RawSoftPageFaultEvent(42, 11, SoftPageFaultKind.TransitionFault, 0UL, 0UL, 1L));
        softFaults.OnNext(new RawSoftPageFaultEvent(42, 11, SoftPageFaultKind.CopyOnWrite, 0UL, 0UL, 2L));
        softFaults.OnNext(new RawSoftPageFaultEvent(42, 11, SoftPageFaultKind.DemandZeroFault, 0UL, 0UL, 3L));
        softFaults.OnNext(new RawSoftPageFaultEvent(84, 12, SoftPageFaultKind.GuardPageFault, 0UL, 0UL, 4L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(2);

        var first = samples[0];
        await Assert.That(first.Pid).IsEqualTo(42);
        await Assert.That(first.ProcessNameIndex).IsEqualTo(7);
        await Assert.That(first.SoftFaultCount).IsEqualTo(3);
        await Assert.That(first.FaultsPerSecond).IsGreaterThan(59D);
        await Assert.That(first.FaultsPerSecond).IsLessThan(61D);
        await Assert.That(first.TransitionFaultCount).IsEqualTo(1);
        await Assert.That(first.DemandZeroFaultCount).IsEqualTo(1);
        await Assert.That(first.CopyOnWriteFaultCount).IsEqualTo(1);
        await Assert.That(first.GuardPageFaultCount).IsEqualTo(0);
        await Assert.That(first.WorkingSetBytes).IsEqualTo(128UL * 1024 * 1024);

        var second = samples[1];
        await Assert.That(second.Pid).IsEqualTo(84);
        await Assert.That(second.ProcessNameIndex).IsEqualTo(9);
        await Assert.That(second.SoftFaultCount).IsEqualTo(1);
        await Assert.That(second.GuardPageFaultCount).IsEqualTo(1);
        await Assert.That(second.WorkingSetBytes).IsEqualTo(256UL * 1024 * 1024);
    }
}
