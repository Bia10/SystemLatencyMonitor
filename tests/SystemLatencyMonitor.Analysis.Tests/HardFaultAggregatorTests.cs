using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class HardFaultAggregatorTests
{
    [Test]
    public async Task Samples_EmitRankedWorstOffenderSnapshot()
    {
        var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new HardFaultAggregator(
            hardFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<ProcessHardFaultSample>>(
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

        hardFaults.OnNext(new RawHardFaultEvent(42, 11, 2.5D, 0UL, 0UL, 0UL, 4096U, 1L));
        hardFaults.OnNext(new RawHardFaultEvent(42, 11, 3.5D, 0UL, 0UL, 0UL, 8192U, 2L));
        hardFaults.OnNext(new RawHardFaultEvent(84, 12, 5.0D, 0UL, 0UL, 0UL, 16384U, 3L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(2);

        var worstOffender = samples[0];
        await Assert.That(worstOffender.Pid).IsEqualTo(42);
        await Assert.That(worstOffender.ProcessNameIndex).IsEqualTo(7);
        await Assert.That(worstOffender.HardFaultCount).IsEqualTo(2);
        await Assert.That(worstOffender.FaultsPerSecond).IsGreaterThan(39D);
        await Assert.That(worstOffender.FaultsPerSecond).IsLessThan(41D);
        await Assert.That(worstOffender.TotalStallMilliseconds).IsEqualTo(6D);
        await Assert.That(worstOffender.AverageStallMilliseconds).IsEqualTo(3D);
        await Assert.That(worstOffender.PeakStallMilliseconds).IsEqualTo(3.5D);
        await Assert.That(worstOffender.StallSharePercent).IsGreaterThan(54D);
        await Assert.That(worstOffender.StallSharePercent).IsLessThan(55D);
        await Assert.That(worstOffender.ReadBytes).IsEqualTo(12288UL);
        await Assert.That(worstOffender.WorkingSetBytes).IsEqualTo(128UL * 1024 * 1024);
        await Assert.That(worstOffender.PagefileUsageBytes).IsEqualTo(32UL * 1024 * 1024);
        await Assert.That(worstOffender.PrivateBytes).IsEqualTo(64UL * 1024 * 1024);

        var second = samples[1];
        await Assert.That(second.Pid).IsEqualTo(84);
        await Assert.That(second.ProcessNameIndex).IsEqualTo(9);
        await Assert.That(second.HardFaultCount).IsEqualTo(1);
        await Assert.That(second.TotalStallMilliseconds).IsEqualTo(5D);
        await Assert.That(second.AverageStallMilliseconds).IsEqualTo(5D);
        await Assert.That(second.PeakStallMilliseconds).IsEqualTo(5D);
        await Assert.That(second.StallSharePercent).IsGreaterThan(45D);
        await Assert.That(second.StallSharePercent).IsLessThan(46D);
        await Assert.That(second.ReadBytes).IsEqualTo(16384UL);
        await Assert.That(second.WorkingSetBytes).IsEqualTo(256UL * 1024 * 1024);
        await Assert.That(second.PagefileUsageBytes).IsEqualTo(48UL * 1024 * 1024);
        await Assert.That(second.PrivateBytes).IsEqualTo(96UL * 1024 * 1024);
    }

    [Test]
    public async Task Samples_AssignUnresolvedKernelFaultsToSystemProcess()
    {
        var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new HardFaultAggregator(
            hardFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<ProcessHardFaultSample>>(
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
            new ProcessMemorySnapshot(4, 11, 16UL * 1024 * 1024, 4UL * 1024 * 1024, 8UL * 1024 * 1024),
        ]);
        hardFaults.OnNext(new RawHardFaultEvent(uint.MaxValue, 11, 2.5D, 0UL, 0UL, 0UL, 4096U, 1L));
        hardFaults.OnNext(new RawHardFaultEvent(42U, 12, 3.0D, 0UL, 0UL, 0UL, 8192U, 2L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(2);

        var system = samples.First(s => s.Pid == 4);
        await Assert.That(system.ProcessNameIndex).IsEqualTo(11);
        await Assert.That(system.HardFaultCount).IsEqualTo(1);
        await Assert.That(system.TotalStallMilliseconds).IsEqualTo(2.5D);
        await Assert.That(system.ReadBytes).IsEqualTo(4096UL);
        await Assert.That(system.WorkingSetBytes).IsEqualTo(16UL * 1024 * 1024);

        var pidOnly = samples.First(s => s.Pid == 42);
        await Assert.That(pidOnly.ProcessNameIndex).IsEqualTo(-1);
        await Assert.That(pidOnly.HardFaultCount).IsEqualTo(1);
        await Assert.That(pidOnly.TotalStallMilliseconds).IsEqualTo(3D);
        await Assert.That(pidOnly.ReadBytes).IsEqualTo(8192UL);
        await Assert.That(pidOnly.WorkingSetBytes).IsEqualTo(0UL);
    }

    [Test]
    public async Task Samples_RetainLastKnownSnapshotAfterCollectorDropsPid()
    {
        var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new HardFaultAggregator(
            hardFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<ProcessHardFaultSample>>(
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
        ]);
        processSnapshots.SetSnapshots([]);

        hardFaults.OnNext(new RawHardFaultEvent(42U, 11, 3.0D, 0UL, 0UL, 0UL, 8192U, 2L));

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(1);
        await Assert.That(samples[0].Pid).IsEqualTo(42);
        await Assert.That(samples[0].ProcessNameIndex).IsEqualTo(7);
        await Assert.That(samples[0].WorkingSetBytes).IsEqualTo(128UL * 1024 * 1024);
        await Assert.That(samples[0].PagefileUsageBytes).IsEqualTo(32UL * 1024 * 1024);
        await Assert.That(samples[0].PrivateBytes).IsEqualTo(64UL * 1024 * 1024);
    }

    [Test]
    public async Task Samples_PropagateLatestResolvedFileName()
    {
        var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new HardFaultAggregator(
            hardFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<ProcessHardFaultSample>>(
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
        ]);

        hardFaults.OnNext(
            new RawHardFaultEvent(42, 11, 2.5D, 0UL, 0UL, 0x1234UL, 4096U, 1L, "\\Windows\\System32\\kernel32.dll")
        );

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples[0].LatestFileName).IsEqualTo("\\Windows\\System32\\kernel32.dll");
    }

    [Test]
    public async Task Samples_EmitAllProcessesBeyondPreviousFixedCap()
    {
        const int processCount = 300;

        var hardFaults = new Subject<RawHardFaultEvent>();
        var processSnapshots = new FakeProcessSnapshotProvider();
        await using var aggregator = new HardFaultAggregator(
            hardFaults,
            processSnapshots,
            TimeSpan.FromMilliseconds(50)
        );

        var tcs = new TaskCompletionSource<IReadOnlyList<ProcessHardFaultSample>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var subscription = aggregator.Samples.Subscribe(samples =>
        {
            if (samples.Count == processCount)
            {
                tcs.TrySetResult(samples);
            }
        });

        var snapshots = new ProcessMemorySnapshot[processCount];
        for (var index = 0; index < processCount; index++)
        {
            var pid = 10_000 + index;
            snapshots[index] = new ProcessMemorySnapshot(
                pid,
                index,
                128UL * 1024 * 1024,
                64UL * 1024 * 1024,
                32UL * 1024 * 1024
            );
            hardFaults.OnNext(
                new RawHardFaultEvent((uint)pid, (uint)(pid + 1), 1.0D + index, 0UL, 0UL, 0UL, 4096U, index)
            );
        }

        processSnapshots.SetSnapshots(snapshots);

        var samples = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.That(samples.Count).IsEqualTo(processCount);
        await Assert.That(samples.Any(static sample => sample.Pid == 10_299)).IsTrue();
    }
}
