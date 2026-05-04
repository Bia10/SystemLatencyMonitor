using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.Reactive;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class UiCoordinatorTests
{
    [Test]
    public async Task RefreshRateSubscriptionCoordinator_RebindsAndDisposesPreviousSubscription()
    {
        using var settings = new UiRefreshSettings(60);
        var boundIntervals = new List<TimeSpan>();
        var disposedIntervals = new List<TimeSpan>();

        using var coordinator = new RefreshRateSubscriptionCoordinator(
            settings,
            interval =>
            {
                boundIntervals.Add(interval);
                return new CallbackDisposable(() => disposedIntervals.Add(interval));
            }
        );

        settings.SetRefreshRateHz(120);

        var expected60HzInterval = TimeSpan.FromTicks((long)Math.Round(TimeSpan.TicksPerSecond / 60D));
        var expected120HzInterval = TimeSpan.FromTicks((long)Math.Round(TimeSpan.TicksPerSecond / 120D));

        await Assert.That(boundIntervals.Count).IsEqualTo(2);
        await Assert.That(disposedIntervals.Count).IsEqualTo(1);
        await Assert.That(boundIntervals[0]).IsEqualTo(expected60HzInterval);
        await Assert.That(boundIntervals[1]).IsEqualTo(expected120HzInterval);

        coordinator.Dispose();

        await Assert.That(disposedIntervals.Count).IsEqualTo(2);
    }

    [Test]
    public async Task RefreshRateSubscriptionCoordinator_Dispose_IsIdempotent()
    {
        using var settings = new UiRefreshSettings(60);
        var disposeCount = 0;

        var coordinator = new RefreshRateSubscriptionCoordinator(
            settings,
            _ => new CallbackDisposable(() => disposeCount++)
        );

        coordinator.Dispose();
        coordinator.Dispose();

        await Assert.That(disposeCount).IsEqualTo(1);
    }

    [Test]
    public async Task DriverSelectionCoordinator_KeepsPinnedEventDetailsWhenRowFallsOutOfLiveGrid()
    {
        var coordinator = new DriverSelectionCoordinator();
        var selectedRow = CreateInterruptEventRow(sequenceId: 7, driver: "ndis.sys", cpuIndex: 3);

        var initial = coordinator.RecordSelectedEvent(selectedRow);
        var reconciled = coordinator.ReconcileRecentEvents(Array.Empty<InterruptEventRowViewModel>());

        await Assert.That(initial.HasSelectedEvent).IsTrue();
        await Assert.That(reconciled.HasSelectedEvent).IsTrue();
        await Assert.That(reconciled.SelectedEvent).IsNull();
        await Assert.That(reconciled.Headline).IsEqualTo(initial.Headline);
        await Assert.That(reconciled.Details).IsEqualTo(initial.Details);
    }

    [Test]
    public async Task ProcessSelectionCoordinator_RestoresUserSelectedProcessByPidAcrossRowRebuilds()
    {
        var coordinator = new ProcessSelectionCoordinator();
        var firstRow = CreateProcessRow(pidValue: 42, fileName: "alpha.exe", recentFaultsPerSecond: "1.25");
        var secondRow = CreateProcessRow(pidValue: 84, fileName: "beta.exe", recentFaultsPerSecond: "2.50");

        var rebuiltSecondRow = CreateProcessRow(pidValue: 84, fileName: "beta.exe", recentFaultsPerSecond: "3.75");
        var rebuiltFirstRow = CreateProcessRow(pidValue: 42, fileName: "alpha.exe", recentFaultsPerSecond: "0.50");

        await AssertPidSelectionRestored(
            firstRow,
            secondRow,
            rebuiltFirstRow,
            rebuiltSecondRow,
            reconcileRows: coordinator.ReconcileRows,
            select: coordinator.Select,
            hasSelection: static selection => selection.HasSelectedProcess,
            getSelectedRow: static selection => selection.SelectedProcess,
            getHeadline: static selection => selection.Headline,
            getDetails: static selection => selection.Details,
            expectedHeadlineFragment: "beta.exe",
            expectedDetailsFragment: "Recent rate: 3.75 faults/s"
        );
    }

    [Test]
    public async Task ProcessSelectionCoordinator_IncludesLatestHardFaultFileWhenAvailable()
    {
        var coordinator = new ProcessSelectionCoordinator();
        var row = CreateProcessRow(
            pidValue: 42,
            fileName: "alpha.exe",
            recentFaultsPerSecond: "1.25",
            latestFileName: "C:\\Windows\\System32\\kernel32.dll"
        );

        var selection = coordinator.Select(row, userInitiated: true);

        await Assert.That(selection.Details).Contains("Latest file:");
        await Assert.That(selection.Details).Contains("C:\\Windows\\System32\\kernel32.dll");
    }

    [Test]
    public async Task SoftFaultSelectionCoordinator_RestoresUserSelectedProcessByPidAcrossRowRebuilds()
    {
        var coordinator = new SoftFaultSelectionCoordinator();
        var firstRow = CreateSoftFaultProcessRow(pidValue: 42, fileName: "alpha.exe", recentFaultsPerSecond: "1.25");
        var secondRow = CreateSoftFaultProcessRow(pidValue: 84, fileName: "beta.exe", recentFaultsPerSecond: "2.50");

        var rebuiltSecondRow = CreateSoftFaultProcessRow(
            pidValue: 84,
            fileName: "beta.exe",
            recentFaultsPerSecond: "3.75"
        );
        var rebuiltFirstRow = CreateSoftFaultProcessRow(
            pidValue: 42,
            fileName: "alpha.exe",
            recentFaultsPerSecond: "0.50"
        );

        await AssertPidSelectionRestored(
            firstRow,
            secondRow,
            rebuiltFirstRow,
            rebuiltSecondRow,
            reconcileRows: coordinator.ReconcileRows,
            select: coordinator.Select,
            hasSelection: static selection => selection.HasSelectedProcess,
            getSelectedRow: static selection => selection.SelectedProcess,
            getHeadline: static selection => selection.Headline,
            getDetails: static selection => selection.Details,
            expectedHeadlineFragment: "beta.exe",
            expectedDetailsFragment: "Recent rate: 3.75 faults/s"
        );
    }

    private static async Task AssertPidSelectionRestored<TRow, TSelectionState>(
        TRow firstRow,
        TRow secondRow,
        TRow rebuiltFirstRow,
        TRow rebuiltSecondRow,
        Func<IReadOnlyList<TRow>, TSelectionState> reconcileRows,
        Func<TRow, bool, TSelectionState> select,
        Func<TSelectionState, bool> hasSelection,
        Func<TSelectionState, TRow?> getSelectedRow,
        Func<TSelectionState, string> getHeadline,
        Func<TSelectionState, string> getDetails,
        string expectedHeadlineFragment,
        string expectedDetailsFragment
    )
        where TRow : class
    {
        var autoSelection = reconcileRows([firstRow, secondRow]);
        var userSelection = select(secondRow, true);
        var restored = reconcileRows([rebuiltSecondRow, rebuiltFirstRow]);

        await Assert.That(hasSelection(autoSelection)).IsTrue();
        await Assert.That(ReferenceEquals(getSelectedRow(autoSelection), firstRow)).IsTrue();
        await Assert.That(getHeadline(userSelection)).Contains(expectedHeadlineFragment);
        await Assert.That(hasSelection(restored)).IsTrue();
        await Assert.That(ReferenceEquals(getSelectedRow(restored), rebuiltSecondRow)).IsTrue();
        await Assert.That(getDetails(restored)).Contains(expectedDetailsFragment);
    }

    private static InterruptEventRowViewModel CreateInterruptEventRow(long sequenceId, string driver, byte cpuIndex)
    {
        var row = new InterruptEventRowViewModel();
        var sample = new SessionInterruptEvent(
            SessionInterruptKind.Dpc,
            new SessionDriverInfo(
                driver,
                "driver description",
                "driver company",
                "1.0.0",
                $"C:\\drivers\\{driver}",
                0x1000,
                4096
            ),
            RoutineAddress: 0x1100,
            CpuIndex: cpuIndex,
            DurationMicroseconds: 125D,
            TimestampQpc: 123456L
        );

        row.Apply(
            new RecentInterruptEventSnapshot(
                SlotIndex: 0,
                SequenceId: sequenceId,
                Kind: "DPC",
                Driver: driver,
                Cpu: cpuIndex.ToString(),
                DurationUs: "125.000",
                RoutineAddress: "0x1100",
                TimestampQpc: "123456",
                Sample: sample,
                DriverInfo: sample.Driver
            )
        );

        return row;
    }

    private static ProcessRowViewModel CreateProcessRow(
        int pidValue,
        string fileName,
        string recentFaultsPerSecond,
        string? latestFileName = null
    )
    {
        var row = new ProcessRowViewModel();
        row.Apply(
            new ProcessRowSnapshot(
                pidValue,
                fileName,
                pidValue.ToString(),
                SessionHardFaultCountText: "10",
                RecentFaultsPerSecondText: recentFaultsPerSecond,
                SessionTotalStallMsText: "5.0",
                AverageStallMsText: "0.5",
                PeakStallMsText: "1.5",
                SessionReadMbText: "2.0",
                CurrentStallSharePercentText: "10.0",
                CurrentOverheadPercentText: "4.0",
                SessionOverheadPercentText: "6.0",
                WorkingSetMbText: "128",
                PrivateMbText: "64",
                PagefileMbText: "32",
                LatestFileNameText: latestFileName ?? string.Empty
            )
        );

        return row;
    }

    private static SoftFaultProcessRowViewModel CreateSoftFaultProcessRow(
        int pidValue,
        string fileName,
        string recentFaultsPerSecond
    )
    {
        var row = new SoftFaultProcessRowViewModel();
        row.Apply(
            new SoftFaultProcessRowSnapshot(
                pidValue,
                fileName,
                pidValue.ToString(),
                SoftFaultCountText: "10",
                RecentFaultsPerSecondText: recentFaultsPerSecond,
                TransitionFaultCountText: "4",
                DemandZeroFaultCountText: "3",
                CopyOnWriteFaultCountText: "2",
                GuardPageFaultCountText: "1",
                WorkingSetMbText: "128",
                PrivateMbText: "64",
                PagefileMbText: "32"
            )
        );

        return row;
    }

    private sealed class CallbackDisposable(Action dispose) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            dispose();
        }
    }
}
