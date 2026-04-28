using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class DriverRowStateTests
{
    [Test]
    public async Task DpcRowState_PublishesDriverDescription()
    {
        var state = new DpcDriverRowState(driverIdentity: @"C:\Windows\System32\drivers\ndis.sys");
        var metadata = new DriverMetadataDisplay(
            "ndis.sys",
            "Network Driver Interface Specification",
            "Microsoft",
            "10.0.0",
            "0x1000-0x1FFF",
            "4.0",
            @"C:\Windows\System32\drivers\ndis.sys"
        );

        state.ApplyEvent(
            new SessionInterruptEvent(
                SessionInterruptKind.Dpc,
                CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
                0x1200UL,
                2,
                18.5D,
                1234L
            ),
            metadata
        );

        var row = state.ToRowViewModel(totalSessionDurationMicroseconds: 18.5D);

        await Assert.That(row.DriverDescription).IsEqualTo("Network Driver Interface Specification");
    }

    [Test]
    public async Task IsrRowState_PublishesDriverDescription()
    {
        var state = new IsrDriverRowState(driverIdentity: @"C:\Windows\System32\drivers\storport.sys");
        var metadata = new DriverMetadataDisplay(
            "storport.sys",
            "Storage Port Driver",
            "Microsoft",
            "10.0.0",
            "0x2000-0x2FFF",
            "8.0",
            @"C:\Windows\System32\drivers\storport.sys"
        );

        state.ApplyEvent(
            new SessionInterruptEvent(
                SessionInterruptKind.Isr,
                CreateDriverInfo("storport.sys", @"C:\Windows\System32\drivers\storport.sys", 0x2000UL),
                0x2200UL,
                1,
                9.25D,
                5678L
            ),
            metadata
        );

        var row = state.ToRowViewModel(totalSessionDurationMicroseconds: 9.25D);

        await Assert.That(row.DriverDescription).IsEqualTo("Storage Port Driver");
    }

    [Test]
    public async Task DpcRowViewModel_ApplyUpdatesExistingInstance()
    {
        var row = new DpcRowViewModel();

        row.Apply(
            new InterruptRowSnapshot(
                @"C:\Windows\System32\drivers\ndis.sys",
                "ndis.sys",
                "Network Driver Interface Specification",
                "Microsoft",
                "10.0.0",
                "0x1000-0x1FFF",
                "4.0",
                @"C:\Windows\System32\drivers\ndis.sys",
                "18.500",
                "9.250",
                "0.019",
                "100.00",
                2,
                "1",
                "0",
                "1",
                "0",
                1,
                0,
                1,
                0
            )
        );

        row.Apply(
            new InterruptRowSnapshot(
                @"C:\Windows\System32\drivers\ndis.sys",
                "ndis.sys",
                "Network Driver Interface Specification",
                "Microsoft",
                "10.0.1",
                "0x1000-0x1FFF",
                "4.0",
                @"C:\Windows\System32\drivers\ndis.sys",
                "20.000",
                "10.000",
                "0.020",
                "100.00",
                3,
                "1",
                "1",
                "2",
                "0",
                1,
                1,
                2,
                0
            )
        );

        await Assert.That(row.Count).IsEqualTo(3);
        await Assert.That(row.Version).IsEqualTo("10.0.1");
        await Assert.That(row.PeakUs).IsEqualTo("20.000");
        await Assert.That(row.Count250to500usValue).IsEqualTo(1);
        await Assert.That(row.Count500to999usValue).IsEqualTo(2);
    }

    [Test]
    public async Task DpcRowState_SplitsRequestedLatencyBuckets()
    {
        var state = new DpcDriverRowState(driverIdentity: @"C:\Windows\System32\drivers\ndis.sys");
        var metadata = new DriverMetadataDisplay(
            "ndis.sys",
            "Network Driver Interface Specification",
            "Microsoft",
            "10.0.0",
            "0x1000-0x1FFF",
            "4.0",
            @"C:\Windows\System32\drivers\ndis.sys"
        );

        state.ApplyEvent(
            new SessionInterruptEvent(
                SessionInterruptKind.Dpc,
                CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
                0x1200UL,
                2,
                100D,
                1234L
            ),
            metadata
        );
        state.ApplyEvent(
            new SessionInterruptEvent(
                SessionInterruptKind.Dpc,
                CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
                0x1200UL,
                2,
                300D,
                1235L
            ),
            metadata
        );
        state.ApplyEvent(
            new SessionInterruptEvent(
                SessionInterruptKind.Dpc,
                CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
                0x1200UL,
                2,
                750D,
                1236L
            ),
            metadata
        );
        state.ApplyEvent(
            new SessionInterruptEvent(
                SessionInterruptKind.Dpc,
                CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
                0x1200UL,
                2,
                1500D,
                1237L
            ),
            metadata
        );

        var row = state.ToRowViewModel(totalSessionDurationMicroseconds: 2650D);

        await Assert.That(row.CountBelow250usValue).IsEqualTo(1);
        await Assert.That(row.Count250to500usValue).IsEqualTo(1);
        await Assert.That(row.Count500to999usValue).IsEqualTo(1);
        await Assert.That(row.Count1000usPlusValue).IsEqualTo(1);
    }

    [Test]
    public async Task InterruptEventRowViewModel_ApplyUpdatesExistingInstance()
    {
        var row = new InterruptEventRowViewModel();
        var firstSample = new SessionInterruptEvent(
            SessionInterruptKind.Dpc,
            CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
            0x1200UL,
            2,
            18.5D,
            1234L
        );
        var secondSample = new SessionInterruptEvent(
            SessionInterruptKind.Isr,
            CreateDriverInfo("storport.sys", @"C:\Windows\System32\drivers\storport.sys", 0x2000UL),
            0x2200UL,
            1,
            9.25D,
            5678L
        );

        row.Apply(
            new RecentInterruptEventSnapshot(
                4,
                10,
                "DPC",
                "ndis.sys",
                "2",
                "18.500",
                "0x1200",
                "1,234",
                firstSample,
                CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL)
            )
        );

        row.Apply(
            new RecentInterruptEventSnapshot(
                4,
                11,
                "ISR",
                "storport.sys",
                "1",
                "9.250",
                "0x2200",
                "5,678",
                secondSample,
                CreateDriverInfo("storport.sys", @"C:\Windows\System32\drivers\storport.sys", 0x2000UL)
            )
        );

        await Assert.That(row.SequenceId).IsEqualTo(11);
        await Assert.That(row.Kind).IsEqualTo("ISR");
        await Assert.That(row.Driver).IsEqualTo("storport.sys");
        await Assert.That(row.Sample.TimestampQpc).IsEqualTo(5678L);
    }

    [Test]
    public async Task InterruptEventRowViewModel_ToPinnedEventRetainsSelectionData()
    {
        var row = new InterruptEventRowViewModel();
        var sample = new SessionInterruptEvent(
            SessionInterruptKind.Dpc,
            CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL),
            0x1200UL,
            2,
            18.5D,
            1234L
        );
        var driverInfo = CreateDriverInfo("ndis.sys", @"C:\Windows\System32\drivers\ndis.sys", 0x1000UL);

        row.Apply(
            new RecentInterruptEventSnapshot(
                4,
                10,
                "DPC",
                "ndis.sys",
                "2",
                "18.500",
                "0x1200",
                "1,234",
                sample,
                driverInfo
            )
        );

        var pinned = row.ToPinnedEvent();

        await Assert.That(pinned.HasValue).IsTrue();
        await Assert.That(pinned.SequenceId).IsEqualTo(10);
        await Assert.That(pinned.Driver).IsEqualTo("ndis.sys");
        await Assert.That(pinned.Sample.RoutineAddress).IsEqualTo(0x1200UL);
    }

    [Test]
    public async Task RecentEventFilter_MatchesOnlyRequestedKindAboveThreshold()
    {
        var highIsr = CreateInterruptEventRow(
            sequenceId: 20,
            kind: SessionInterruptKind.Isr,
            driver: "Wdf01000.sys",
            durationMicroseconds: 25_000D
        );
        var lowIsr = CreateInterruptEventRow(
            sequenceId: 21,
            kind: SessionInterruptKind.Isr,
            driver: "Wdf01000.sys",
            durationMicroseconds: 19_000D
        );
        var highDpc = CreateInterruptEventRow(
            sequenceId: 22,
            kind: SessionInterruptKind.Dpc,
            driver: "nvlddmkm.sys",
            durationMicroseconds: 42_000D
        );

        await Assert
            .That(DriverTableViewModel.MatchesRecentEventFilter(highIsr, RecentInterruptKindFilter.IsrOnly, 20_000D))
            .IsTrue();
        await Assert
            .That(DriverTableViewModel.MatchesRecentEventFilter(lowIsr, RecentInterruptKindFilter.IsrOnly, 20_000D))
            .IsFalse();
        await Assert
            .That(DriverTableViewModel.MatchesRecentEventFilter(highDpc, RecentInterruptKindFilter.IsrOnly, 20_000D))
            .IsFalse();
    }

    [Test]
    public async Task InterruptStateProjector_UsesIndependentRecentWindowsPerKind()
    {
        using var projector = new InterruptStateProjector();
        var samples = new SessionInterruptEvent[InterruptStateProjector.RecentEventCapacity + 8];
        samples[0] = CreateInterruptEventSample(
            SessionInterruptKind.Isr,
            "Wdf01000.sys",
            durationMicroseconds: 800D,
            timestampQpc: 1L
        );

        for (var index = 1; index < samples.Length; index++)
        {
            samples[index] = CreateInterruptEventSample(
                SessionInterruptKind.Dpc,
                "nvlddmkm.sys",
                durationMicroseconds: 600D + index,
                timestampQpc: index + 1L
            );
        }

        var snapshot = projector.AccumulateAndBuildSnapshot(samples);
        try
        {
            await Assert.That(snapshot.AllRecentEvents.Count).IsEqualTo(InterruptStateProjector.RecentEventCapacity);
            await Assert.That(snapshot.IsrRecentEvents.Count).IsEqualTo(1);
            await Assert.That(snapshot.DpcRecentEvents.Count).IsEqualTo(InterruptStateProjector.RecentEventCapacity);
            await Assert.That(snapshot.IsrRecentEvents[0].Kind).IsEqualTo("ISR");
            await Assert.That(snapshot.IsrRecentEvents[0].Driver).IsEqualTo("Wdf01000.sys");
            await Assert.That(snapshot.DpcRecentEvents[0].Kind).IsEqualTo("DPC");
        }
        finally
        {
            snapshot.DpcRows?.Dispose();
            snapshot.IsrRows?.Dispose();
            snapshot.AllRecentEvents.Dispose();
            snapshot.IsrRecentEvents.Dispose();
            snapshot.DpcRecentEvents.Dispose();
        }
    }

    private static SessionDriverInfo CreateDriverInfo(string name, string fullPath, ulong baseAddress) =>
        new(name, string.Empty, string.Empty, string.Empty, fullPath, baseAddress, 0x1000UL);

    private static InterruptEventRowViewModel CreateInterruptEventRow(
        long sequenceId,
        SessionInterruptKind kind,
        string driver,
        double durationMicroseconds
    )
    {
        var row = new InterruptEventRowViewModel();
        var driverInfo = CreateDriverInfo(driver, $@"C:\Windows\System32\drivers\{driver}", 0x1000UL);
        var sample = new SessionInterruptEvent(kind, driverInfo, 0x1200UL, 2, durationMicroseconds, 1234L);

        row.Apply(
            new RecentInterruptEventSnapshot(
                4,
                sequenceId,
                kind == SessionInterruptKind.Isr ? "ISR" : "DPC",
                driver,
                "2",
                durationMicroseconds.ToString("N3"),
                "0x1200",
                "1,234",
                sample,
                driverInfo
            )
        );

        return row;
    }

    private static SessionInterruptEvent CreateInterruptEventSample(
        SessionInterruptKind kind,
        string driver,
        double durationMicroseconds,
        long timestampQpc
    )
    {
        var driverInfo = CreateDriverInfo(driver, $@"C:\Windows\System32\drivers\{driver}", 0x1000UL);

        return new SessionInterruptEvent(kind, driverInfo, 0x1200UL, 2, durationMicroseconds, timestampQpc);
    }
}
