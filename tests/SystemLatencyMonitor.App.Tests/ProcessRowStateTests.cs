using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class ProcessRowStateTests
{
    [Test]
    public async Task AdvanceWindow_SmoothsRecentFaultRateAcrossQuietTicks()
    {
        var state = new ProcessRowState(42, "RuntimeBroker.exe");

        var applied = state.ApplyWindow(
            new SessionProcessHardFaultSample(
                42,
                "RuntimeBroker.exe",
                1,
                4D,
                2.8D,
                2.8D,
                2.8D,
                100D,
                1.2D,
                4096UL,
                0UL,
                0UL,
                0UL
            ),
            "RuntimeBroker.exe"
        );

        await Assert.That(applied).IsTrue();
        await Assert.That(state.RecentFaultsPerSecond).IsEqualTo(4D);

        var changed = state.AdvanceWindow();

        await Assert.That(changed).IsTrue();
        await Assert.That(state.RecentFaultsPerSecond).IsEqualTo(2D);
        await Assert.That(state.CurrentStallSharePercent).IsEqualTo(100D);
        await Assert.That(state.CurrentWindowOverheadPercent).IsEqualTo(1.2D);
    }

    [Test]
    public async Task AdvanceWindow_ReturnsFalseWhenQuietStateAlreadySettled()
    {
        var state = new ProcessRowState(42, "RuntimeBroker.exe");

        state.ApplyWindow(
            new SessionProcessHardFaultSample(
                42,
                "RuntimeBroker.exe",
                1,
                4D,
                2.8D,
                2.8D,
                2.8D,
                100D,
                1.2D,
                4096UL,
                0UL,
                0UL,
                0UL
            ),
            "RuntimeBroker.exe"
        );

        for (var index = 0; index < 8; index++)
        {
            _ = state.AdvanceWindow();
        }

        var changed = state.AdvanceWindow();

        await Assert.That(changed).IsFalse();
        await Assert.That(state.RecentFaultsPerSecond).IsEqualTo(0D);
        await Assert.That(state.CurrentStallSharePercent).IsEqualTo(100D);
        await Assert.That(state.CurrentWindowOverheadPercent).IsEqualTo(1.2D);
    }

    [Test]
    public async Task ApplyWindow_DropsOldestCountWhenRollingWindowWraps()
    {
        var state = new ProcessRowState(42, "RuntimeBroker.exe");

        for (var count = 1; count <= 8; count++)
        {
            _ = state.AdvanceWindow();
            state.ApplyWindow(
                new SessionProcessHardFaultSample(
                    42,
                    "RuntimeBroker.exe",
                    count,
                    count,
                    2D,
                    2D / count,
                    2D,
                    100D,
                    1D,
                    0UL,
                    0UL,
                    0UL,
                    0UL
                ),
                "RuntimeBroker.exe"
            );
        }

        await Assert.That(state.RecentFaultsPerSecond).IsEqualTo(4.5D);

        _ = state.AdvanceWindow();
        state.ApplyWindow(
            new SessionProcessHardFaultSample(
                42,
                "RuntimeBroker.exe",
                9,
                9D,
                2D,
                2D / 9D,
                2D,
                100D,
                1D,
                0UL,
                0UL,
                0UL,
                0UL
            ),
            "RuntimeBroker.exe"
        );

        await Assert.That(state.RecentFaultsPerSecond).IsEqualTo(5.5D);
    }

    [Test]
    public async Task UpdateSessionOverhead_ReturnsFalseWhenElapsedTimeDoesNotChange()
    {
        var state = new ProcessRowState(42, "RuntimeBroker.exe");

        state.ApplyWindow(
            new SessionProcessHardFaultSample(
                42,
                "RuntimeBroker.exe",
                2,
                8D,
                10D,
                5D,
                6D,
                100D,
                2D,
                8192UL,
                0UL,
                0UL,
                0UL
            ),
            "RuntimeBroker.exe"
        );

        var changed = state.UpdateSessionOverhead(250D);
        var unchanged = state.UpdateSessionOverhead(250D);

        await Assert.That(changed).IsTrue();
        await Assert.That(unchanged).IsFalse();
        await Assert.That(state.SessionOverheadPercent).IsEqualTo(4D);
    }

    [Test]
    public async Task UpdateSessionOverhead_IgnoresSubDisplayPrecisionChanges()
    {
        var state = new ProcessRowState(42, "RuntimeBroker.exe");

        state.ApplyWindow(
            new SessionProcessHardFaultSample(
                42,
                "RuntimeBroker.exe",
                2,
                8D,
                10D,
                5D,
                6D,
                100D,
                2D,
                8192UL,
                0UL,
                0UL,
                0UL
            ),
            "RuntimeBroker.exe"
        );

        _ = state.UpdateSessionOverhead(2500D);
        var unchanged = state.UpdateSessionOverhead(2500.4D);

        await Assert.That(unchanged).IsFalse();
        await Assert.That(state.SessionOverheadPercent).IsEqualTo(0.39993601023836185D);
    }

    [Test]
    public async Task ProcessRowViewModel_ApplyUpdatesExistingInstance()
    {
        var row = new ProcessRowViewModel();

        row.Apply(
            new ProcessRowSnapshot(
                42,
                "RuntimeBroker.exe",
                "42",
                "2",
                "8.00",
                "10.000",
                "5.000",
                "6.000",
                "0.01",
                "80.00",
                "2.000",
                "4.000",
                "32.00",
                "12.00",
                "8.00",
                "kernel32.dll"
            )
        );

        row.Apply(
            new ProcessRowSnapshot(
                42,
                "RuntimeBroker.exe",
                "42",
                "3",
                "12.00",
                "15.000",
                "5.000",
                "7.500",
                "0.02",
                "75.00",
                "2.500",
                "4.500",
                "36.00",
                "14.00",
                "9.00",
                "pagefile.sys"
            )
        );

        await Assert.That(row.SessionHardFaultCountText).IsEqualTo("3");
        await Assert.That(row.SessionTotalStallMsText).IsEqualTo("15.000");
        await Assert.That(row.WorkingSetMbText).IsEqualTo("36.00");
        await Assert.That(row.LatestFileNameText).IsEqualTo("pagefile.sys");
    }
}
