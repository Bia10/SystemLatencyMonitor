using Microsoft.Extensions.Logging.Abstractions;
using SystemLatencyMonitor.App;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.App.Tests;

public sealed class CpuPanelProjectorTests
{
    [Test]
    public async Task AccumulateAndBuildSnapshot_UsesInterruptEventsForCpuProjection()
    {
        using var projector = new SystemLatencyMonitor.UI.ViewModels.CpuPanelProjector(
            cpuCount: 2,
            coreChartPublishTicks: long.MaxValue
        );

        var chunk = new[]
        {
            CreateEvent(SessionInterruptKind.Isr, cpuIndex: 0, durationMicroseconds: 125D, "storport.sys"),
            CreateEvent(SessionInterruptKind.Dpc, cpuIndex: 0, durationMicroseconds: 750D, "storport.sys"),
            CreateEvent(SessionInterruptKind.Dpc, cpuIndex: 1, durationMicroseconds: 500D, "ndis.sys"),
        };

        var snapshot = projector.AccumulateAndBuildSnapshot(chunk, selectedCpuIndex: 0);
        try
        {
            await Assert.That(snapshot.Rows).IsNotNull();
            await Assert.That(snapshot.Rows!.Count).IsEqualTo(2);

            var cpu0 = snapshot.Rows[0];
            await Assert.That(NormalizeNumericText(cpu0.TotalInterruptMs)).IsEqualTo("0.875");
            await Assert.That(cpu0.IsrCount).IsEqualTo(1);
            await Assert.That(cpu0.DpcCount).IsEqualTo(1);
            await Assert.That(cpu0.TopDriver).IsEqualTo("storport.sys");
            await Assert.That(cpu0.DriverContributions.Count).IsEqualTo(1);

            var contribution = cpu0.DriverContributions[0];
            await Assert.That(contribution.Driver).IsEqualTo("storport.sys");
            await Assert.That(contribution.IsrCount).IsEqualTo(1);
            await Assert.That(contribution.DpcCount).IsEqualTo(1);

            var cpu1 = snapshot.Rows[1];
            await Assert.That(NormalizeNumericText(cpu1.TotalInterruptMs)).IsEqualTo("0.500");
            await Assert.That(cpu1.TopDriver).IsEqualTo("ndis.sys");
            await Assert.That(cpu1.DriverContributions.Count).IsEqualTo(0);
        }
        finally
        {
            snapshot.Rows?.Dispose();
            snapshot.CoreCharts?.Dispose();
            snapshot.SelectedContributions?.Dispose();
        }
    }

    [Test]
    public async Task Build_CreatesMainViewModelGraph()
    {
        await using var graph = AppCompositionRoot.Build(NullLoggerFactory.Instance);

        await Assert.That(graph.SessionService).IsNotNull();
        await Assert.That(graph.MainVm).IsNotNull();
        await Assert.That(graph.MainVm.DriverTable).IsNotNull();
        await Assert.That(graph.MainVm.CpuPanel).IsNotNull();
        await Assert.That(graph.MainVm.Process).IsNotNull();
    }

    private static SessionInterruptEvent CreateEvent(
        SessionInterruptKind kind,
        byte cpuIndex,
        double durationMicroseconds,
        string driverName
    ) =>
        new(
            kind,
            new SessionDriverInfo(driverName, string.Empty, string.Empty, string.Empty, driverName, 0UL, 0UL),
            0x1234UL,
            cpuIndex,
            durationMicroseconds,
            0L
        );

    private static string NormalizeNumericText(string value) => value.Replace('\u00A0', ',').Replace(',', '.');
}
