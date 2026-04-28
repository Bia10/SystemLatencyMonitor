using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.App.Services;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Tests;

public sealed class SessionSampleMapperTests
{
    [Test]
    public async Task MapLatencySample_CopiesFields()
    {
        var mapped = SessionSampleMapper.MapLatencySample(new InterruptLatencySample(12.5D, 20D, 7L));

        await Assert.That(mapped.CurrentMicroseconds).IsEqualTo(12.5D);
        await Assert.That(mapped.PeakMicroseconds).IsEqualTo(20D);
        await Assert.That(mapped.TimestampQpc).IsEqualTo(7L);
    }

    [Test]
    public async Task MapInterruptEvent_UsesDriverMetadataAndKind()
    {
        var registry = new DriverRegistry();
        var driverIndex = registry.Register(
            new DriverInfo(
                "ndis.sys",
                "C:\\Windows\\System32\\drivers\\ndis.sys",
                "Contoso",
                "1.2.3",
                "NDIS Driver",
                0x1234UL,
                0x2000UL
            )
        );

        var mapped = SessionSampleMapper.MapInterruptEvent(
            new InterruptEventSample(InterruptEventKind.Dpc, driverIndex, 0xAAUL, 3, 44.5D, 11L),
            registry
        );

        await Assert.That(mapped.Kind).IsEqualTo(SessionInterruptKind.Dpc);
        await Assert.That(mapped.Driver.Name).IsEqualTo("ndis.sys");
        await Assert.That(mapped.Driver.CompanyName).IsEqualTo("Contoso");
        await Assert.That(mapped.Driver.Description).IsEqualTo("NDIS Driver");
        await Assert.That(mapped.TimestampQpc).IsEqualTo(11L);
    }

    [Test]
    public async Task MapHardFaults_MapsNamesAndRetainsMetrics()
    {
        using var mapped = SessionSampleMapper.MapHardFaults(
            [
                new ProcessHardFaultSample(
                    42,
                    2,
                    5L,
                    2.5D,
                    30D,
                    6D,
                    10D,
                    12D,
                    4D,
                    512UL,
                    1024UL,
                    2048UL,
                    4096UL,
                    "\\Windows\\System32\\kernel32.dll"
                ),
                new ProcessHardFaultSample(-1, -1, 1L, 0.5D, 2D, 2D, 2D, 1D, 0.5D, 64UL, 128UL, 256UL, 512UL),
            ],
            new StubProcessNameRegistry(2, "game.exe")
        );

        await Assert.That(mapped.Count).IsEqualTo(2);
        await Assert.That(mapped[0].ProcessName).IsEqualTo("game.exe");
        await Assert.That(mapped[0].LatestFileName).IsEqualTo("\\Windows\\System32\\kernel32.dll");
        await Assert.That(mapped[0].WindowOverheadPercent).IsEqualTo(4D);
        await Assert.That(mapped[1].ProcessName).IsEqualTo("PID resolution failed");
    }

    [Test]
    public async Task MapSoftFaults_MapsNamesAndRetainsCategoryCounts()
    {
        using var mapped = SessionSampleMapper.MapSoftFaults(
            [new ProcessSoftFaultSample(42, 2, 7L, 14D, 2L, 3L, 1L, 1L, 1024UL, 2048UL, 4096UL)],
            new StubProcessNameRegistry(2, "game.exe")
        );

        await Assert.That(mapped.Count).IsEqualTo(1);
        await Assert.That(mapped[0].ProcessName).IsEqualTo("game.exe");
        await Assert.That(mapped[0].SoftFaultCount).IsEqualTo(7L);
        await Assert.That(mapped[0].DemandZeroFaultCount).IsEqualTo(3L);
        await Assert.That(mapped[0].PrivateBytes).IsEqualTo(4096UL);
    }

    [Test]
    public async Task MapDiagnosis_UsesFormatterAndSeverityMapping()
    {
        var mapped = SessionSampleMapper.MapDiagnosis(
            new DiagnosisEntry(DiagnosisLevel.Critical, 99L, DiagnosisTriggerKind.Dpc, 1500D, 4),
            new StubDiagnosisMessageFormatter("critical")
        );

        await Assert.That(mapped.Level).IsEqualTo(SessionDiagnosisLevel.Critical);
        await Assert.That(mapped.TimestampQpc).IsEqualTo(99L);
        await Assert.That(mapped.Message).IsEqualTo("critical");
    }

    private sealed class StubDiagnosisMessageFormatter(string message) : IDiagnosisMessageFormatter
    {
        public string FormatMessage(in DiagnosisEntry entry) => message;
    }

    private sealed class StubProcessNameRegistry(int index, string name) : IProcessNameRegistry
    {
        public string GetNameString(int candidateIndex) => candidateIndex == index ? name : string.Empty;
    }
}
