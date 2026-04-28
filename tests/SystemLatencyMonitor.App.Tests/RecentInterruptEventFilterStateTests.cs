using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class RecentInterruptEventFilterStateTests
{
    [Test]
    public async Task TryUpdateMinimumDuration_RejectsNegativeValueAndPreservesThreshold()
    {
        using var state = new RecentInterruptEventFilterState();

        await Assert.That(state.TryUpdateMinimumDuration("125", out var firstError)).IsTrue();
        await Assert.That(firstError).IsNull();
        await Assert.That(state.MinimumDurationUs).IsEqualTo(125D);

        await Assert.That(state.TryUpdateMinimumDuration("-5", out var invalidSummary)).IsFalse();
        await Assert.That(state.MinimumDurationUs).IsEqualTo(125D);
        await Assert.That(invalidSummary).Contains("125");
    }

    [Test]
    public async Task Apply_FiltersByKindAndMinimumDuration()
    {
        using var state = new RecentInterruptEventFilterState();
        state.TryUpdateMinimumDuration("500", out _);

        var rows = new[]
        {
            CreateRow(SessionInterruptKind.Isr, 200D, 1),
            CreateRow(SessionInterruptKind.Dpc, 600D, 2),
            CreateRow(SessionInterruptKind.Isr, 700D, 3),
        };

        var result = state.Apply(rows, RecentInterruptKindFilter.IsrOnly);

        await Assert.That(result.Rows.Count).IsEqualTo(1);
        await Assert.That(result.Rows[0].SequenceId).IsEqualTo(3L);
        await Assert.That(result.Rows[0].Sample.Kind).IsEqualTo(SessionInterruptKind.Isr);
        await Assert.That(result.Rows[0].Sample.DurationMicroseconds).IsEqualTo(700D);
    }

    [Test]
    public async Task Apply_UsesWaitingSummaryWhenNoRowsExist()
    {
        using var state = new RecentInterruptEventFilterState();

        var result = state.Apply(Array.Empty<InterruptEventRowViewModel>(), RecentInterruptKindFilter.DpcOnly);

        await Assert.That(result.Rows.Count).IsEqualTo(0);
        await Assert.That(result.Summary).IsEqualTo("Waiting for recent DPC events to populate the live grid.");
    }

    private static InterruptEventRowViewModel CreateRow(
        SessionInterruptKind kind,
        double durationMicroseconds,
        long sequenceId
    )
    {
        var row = new InterruptEventRowViewModel();
        var driver = new SessionDriverInfo(
            "driver.sys",
            "Driver",
            "Contoso",
            "1.0.0",
            @"C:\\drivers\\driver.sys",
            0x1000UL,
            0x2000UL
        );
        var sample = new SessionInterruptEvent(kind, driver, 0x1234UL, 2, durationMicroseconds, 99L);

        row.Apply(
            new RecentInterruptEventSnapshot(
                0,
                sequenceId,
                kind == SessionInterruptKind.Isr ? "ISR" : "DPC",
                driver.Name,
                sample.CpuIndex.ToString(),
                durationMicroseconds.ToString("N3"),
                "0x1234",
                sample.TimestampQpc.ToString("N0"),
                sample,
                driver
            )
        );

        return row;
    }
}
