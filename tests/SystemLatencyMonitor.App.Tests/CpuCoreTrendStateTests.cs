using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class CpuCoreTrendStateTests
{
    [Test]
    public async Task PrepareNextSample_RetainsNewestSamplesAcrossWrap()
    {
        var state = new CpuCoreTrendState();
        CpuCoreChartViewModel? latest = null;

        try
        {
            for (var sample = 1; sample <= 50; sample++)
            {
                latest?.Dispose();
                latest = state.PrepareNextSample(
                    cpuIndex: 3,
                    windowMilliseconds: sample,
                    windowDurationMilliseconds: 250D
                );
            }

            await Assert.That(latest).IsNotNull();
            await Assert.That(latest!.Bars.Count).IsEqualTo(48);
            await Assert.That(latest.Bars[0].Fill).IsEqualTo(TrendBarFill.Medium);
            await Assert.That(latest.Bars[^1].Fill).IsEqualTo(TrendBarFill.Critical);
            await Assert.That(latest.Bars[^1].IsLatest).IsTrue();
            await Assert.That(latest.Bars[0].HeightRatio).IsGreaterThan(0.059D);
            await Assert.That(latest.Bars[0].HeightRatio).IsLessThan(0.061D);
            await Assert.That(latest.Bars[^1].HeightRatio).IsEqualTo(1D);
        }
        finally
        {
            latest?.Dispose();
        }
    }

    [Test]
    public async Task PrepareNextSample_UsesWindowUtilizationForSeverity()
    {
        var state = new CpuCoreTrendState();
        CpuCoreChartViewModel? latest = null;

        try
        {
            latest = state.PrepareNextSample(cpuIndex: 2, windowMilliseconds: 0.45D, windowDurationMilliseconds: 250D);

            await Assert.That(latest.Bars[^1].Fill).IsEqualTo(TrendBarFill.Low);
            await Assert.That(NormalizeNumericText(latest.CurrentWindowText)).Contains("0.18%");
            await Assert.That(latest.SparklineToolTip).Contains("250 ms");
        }
        finally
        {
            latest?.Dispose();
        }
    }

    [Test]
    public async Task PrepareNextSample_UsesRobustScaleForEstablishedBaselineWithOutlier()
    {
        var state = new CpuCoreTrendState();
        CpuCoreChartViewModel? latest = null;

        try
        {
            for (var index = 0; index < 47; index++)
            {
                latest?.Dispose();
                latest = state.PrepareNextSample(
                    cpuIndex: 1,
                    windowMilliseconds: 0.45D,
                    windowDurationMilliseconds: 250D
                );
            }

            latest?.Dispose();
            latest = state.PrepareNextSample(
                cpuIndex: 1,
                windowMilliseconds: 11.925D,
                windowDurationMilliseconds: 250D
            );

            await Assert.That(latest.Bars[^2].HeightRatio).IsGreaterThan(0.8D);
            await Assert.That(latest.Bars[^2].Fill).IsEqualTo(TrendBarFill.Low);
            await Assert.That(latest.Bars[^1].Fill).IsEqualTo(TrendBarFill.High);
        }
        finally
        {
            latest?.Dispose();
        }
    }

    [Test]
    public async Task CpuRowViewModel_ApplyUpdatesExistingInstance()
    {
        var row = new CpuRowViewModel(3);
        IReadOnlyList<CpuDriverRowViewModel> firstContributions =
        [
            new CpuDriverRowViewModel("ndis.sys", 1, 2, "1.000", "2.000", "3.000", "4.000", "50.00"),
        ];
        IReadOnlyList<CpuDriverRowViewModel> secondContributions =
        [
            new CpuDriverRowViewModel("storport.sys", 2, 3, "2.000", "3.000", "5.000", "6.000", "75.00"),
        ];

        row.Apply(new CpuRowSnapshot(3, "3.000", 1, "1.000", 2, "2.000", "ndis.sys", firstContributions));
        row.Apply(new CpuRowSnapshot(3, "5.000", 2, "1.500", 3, "2.500", "storport.sys", secondContributions));

        await Assert.That(row.TopDriver).IsEqualTo("storport.sys");
        await Assert.That(row.TotalInterruptMs).IsEqualTo("5.000");
        await Assert.That(row.DriverContributions[0].Driver).IsEqualTo("storport.sys");
    }

    private static string NormalizeNumericText(string value) => value.Replace('\u00A0', ',').Replace(',', '.');
}
