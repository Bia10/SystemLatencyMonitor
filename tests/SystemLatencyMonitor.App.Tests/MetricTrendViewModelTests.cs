using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class MetricTrendViewModelTests
{
    [Test]
    public async Task PrepareNextSample_InterruptLatencyProfileUsesSeverityBuckets()
    {
        using var viewModel = new MetricTrendViewModel(
            "Latency trend",
            "us",
            "Waiting for samples.",
            "latency samples",
            250D,
            severityProfile: TrendBarSeverityProfile.InterruptLatencyMicroseconds
        );

        MetricTrendSnapshot snapshot = default;
        try
        {
            snapshot = viewModel.PrepareNextSample(0D, "idle");
            snapshot.BarsLease.Dispose();

            snapshot = viewModel.PrepareNextSample(125D, "low");
            snapshot.BarsLease.Dispose();

            snapshot = viewModel.PrepareNextSample(600D, "medium");
            snapshot.BarsLease.Dispose();

            snapshot = viewModel.PrepareNextSample(1500D, "high");
            snapshot.BarsLease.Dispose();

            snapshot = viewModel.PrepareNextSample(2500D, "critical");

            await Assert.That(snapshot.Bars[^5].Fill).IsEqualTo(TrendBarFill.Idle);
            await Assert.That(snapshot.Bars[^4].Fill).IsEqualTo(TrendBarFill.Low);
            await Assert.That(snapshot.Bars[^3].Fill).IsEqualTo(TrendBarFill.Medium);
            await Assert.That(snapshot.Bars[^2].Fill).IsEqualTo(TrendBarFill.High);
            await Assert.That(snapshot.Bars[^1].Fill).IsEqualTo(TrendBarFill.Critical);
            await Assert.That(snapshot.Bars[^1].IsLatest).IsTrue();
        }
        finally
        {
            snapshot.BarsLease.Dispose();
        }
    }

    [Test]
    public async Task FormatHardFaultTrendDetailText_ExplainsPinnedSummaryWindow()
    {
        var detailText = MainWindowViewModel.FormatHardFaultTrendDetailText(0D);

        await Assert.That(detailText).StartsWith("Current ");
        await Assert.That(detailText).Contains("Rolling history of per-window hard-fault stall totals.");
    }

    [Test]
    public async Task CycleWindowBudget_RebuildsVisibleHistoryAroundConfiguredBudget()
    {
        using var viewModel = new MetricTrendViewModel(
            "Latency trend",
            "us",
            "Waiting for samples.",
            "latency samples",
            250D
        );

        MetricTrendSnapshot snapshot = default;
        try
        {
            for (var sample = 1; sample <= 1100; sample++)
            {
                snapshot = viewModel.PrepareNextSample(sample, "detail");
                viewModel.ApplySnapshot(snapshot);
            }

            viewModel.CycleWindowBudget();
            viewModel.CycleWindowBudget();
            viewModel.CycleWindowBudget();
            viewModel.CycleWindowBudget();
            viewModel.CycleWindowBudget();
            viewModel.CycleWindowBudget();
            viewModel.CycleWindowBudget();

            await Assert.That(viewModel.WindowBudgetText.Replace('\u00A0', ',')).IsEqualTo("Window 1,000");
            await Assert.That(viewModel.SampleCountText.Replace('\u00A0', ',')).IsEqualTo("n = 1,000");
            await Assert.That(viewModel.Bars.Count).IsEqualTo(1000);
        }
        finally
        {
            snapshot.BarsLease.Dispose();
        }
    }

    [Test]
    public async Task AutoScale_CanShrinkBelowFallbackFloorForLowVisibleHistory()
    {
        using var viewModel = new MetricTrendViewModel(
            "ISR trend",
            "us",
            "Waiting for ISR samples.",
            "ISR events",
            100D,
            severityProfile: TrendBarSeverityProfile.InterruptExecutionMicroseconds
        );

        MetricTrendSnapshot snapshot = default;
        try
        {
            snapshot = viewModel.PrepareNextSample(0.8D, "detail");
            snapshot.BarsLease.Dispose();

            snapshot = viewModel.PrepareNextSample(4.7D, "detail");

            await Assert.That(snapshot.Bars[^1].HeightRatio).IsGreaterThan(0.95D);
            await Assert.That(snapshot.Bars[^2].HeightRatio).IsGreaterThan(0.15D);
        }
        finally
        {
            snapshot.BarsLease.Dispose();
        }
    }

    [Test]
    public async Task AutoScale_UsesRobustTailWhenEstablishedPopulationContainsOutlier()
    {
        using var viewModel = new MetricTrendViewModel(
            "DPC trend",
            "us",
            "Waiting for DPC samples.",
            "DPC events",
            250D,
            severityProfile: TrendBarSeverityProfile.InterruptExecutionMicroseconds
        );

        MetricTrendSnapshot snapshot = default;
        try
        {
            for (var index = 0; index < 47; index++)
            {
                snapshot = viewModel.PrepareNextSample(10D, "detail");
                snapshot.BarsLease.Dispose();
            }

            snapshot = viewModel.PrepareNextSample(500D, "detail");

            await Assert.That(snapshot.Bars[^1].HeightRatio).IsGreaterThan(0.95D);
            await Assert.That(snapshot.Bars[^2].HeightRatio).IsGreaterThan(0.8D);
        }
        finally
        {
            snapshot.BarsLease.Dispose();
        }
    }

    [Test]
    public async Task ToggleScaleMode_FreezesScaleUntilAutoScalingIsReenabled()
    {
        using var viewModel = new MetricTrendViewModel(
            "Latency trend",
            "us",
            "Waiting for samples.",
            "latency samples",
            250D,
            severityProfile: TrendBarSeverityProfile.InterruptLatencyMicroseconds
        );

        MetricTrendSnapshot snapshot = default;
        try
        {
            snapshot = viewModel.PrepareNextSample(400D, "detail");
            viewModel.ApplySnapshot(snapshot);

            viewModel.ToggleScaleMode();
            var frozenScaleText = viewModel.ScaleText;

            snapshot = viewModel.PrepareNextSample(2400D, "detail");
            viewModel.ApplySnapshot(snapshot);

            await Assert.That(frozenScaleText).StartsWith("Manual-scale ");
            await Assert.That(viewModel.ScaleText).IsEqualTo(frozenScaleText);

            viewModel.ToggleScaleMode();
            snapshot = viewModel.CreateDisplaySnapshot("detail");
            viewModel.ApplySnapshot(snapshot);

            await Assert.That(viewModel.ScaleText).StartsWith("Auto-scale ");
            await Assert.That(viewModel.ScaleText).IsNotEqualTo(frozenScaleText);
        }
        finally
        {
            snapshot.BarsLease.Dispose();
        }
    }
}
