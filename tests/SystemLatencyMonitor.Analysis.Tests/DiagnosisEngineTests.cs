using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.Analysis.Diagnosis.Rules;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class DiagnosisEngineTests
{
    [Test]
    public async Task TryCreateDiagnosis_ReturnsWarningForElevatedLatency()
    {
        var evaluator = CreateEvaluator();

        var created = evaluator.TryCreateDiagnosis(
            DiagnosisInput.ForLatency(new InterruptLatencySample(1200D, 1200D, 42L)),
            out var diagnosis
        );

        await Assert.That(created).IsTrue();
        await Assert.That(diagnosis.Level).IsEqualTo(DiagnosisLevel.Warning);
    }

    [Test]
    public async Task TryCreateDiagnosis_UsesLatencyThresholdBoundaries()
    {
        var evaluator = CreateEvaluator();

        var warningCreated = evaluator.TryCreateDiagnosis(
            DiagnosisInput.ForLatency(new InterruptLatencySample(1000D, 1000D, 42L)),
            out var warningDiagnosis
        );
        var criticalCreated = evaluator.TryCreateDiagnosis(
            DiagnosisInput.ForLatency(new InterruptLatencySample(2000D, 2000D, 43L)),
            out var criticalDiagnosis
        );

        await Assert.That(warningCreated).IsTrue();
        await Assert.That(warningDiagnosis.Level).IsEqualTo(DiagnosisLevel.Warning);
        await Assert.That(criticalCreated).IsTrue();
        await Assert.That(criticalDiagnosis.Level).IsEqualTo(DiagnosisLevel.Critical);
    }

    [Test]
    public async Task FormatMessage_UsesTopDriverForCriticalDpc()
    {
        var registry = new DriverRegistry();
        var driverIndex = registry.Register("ndis.sys".AsSpan());
        var formatter = new DiagnosisMessageFormatter(registry);

        var message = formatter.FormatMessage(
            new DiagnosisEntry(DiagnosisLevel.Critical, 100L, DiagnosisTriggerKind.Dpc, 1200D, driverIndex)
        );

        await Assert.That(message).IsEqualTo("CRITICAL - top DPC driver ndis.sys reached 1200 us.");
    }

    [Test]
    public async Task FormatMessage_UsesTopDriverForWarningDpc()
    {
        var registry = new DriverRegistry();
        var driverIndex = registry.Register("ndis.sys".AsSpan());
        var formatter = new DiagnosisMessageFormatter(registry);

        var message = formatter.FormatMessage(
            new DiagnosisEntry(DiagnosisLevel.Warning, 100L, DiagnosisTriggerKind.Dpc, 700D, driverIndex)
        );

        await Assert
            .That(message)
            .IsEqualTo("Warning - top DPC driver ndis.sys reached 700 us. Monitor the system for sustained spikes.");
    }

    [Test]
    public async Task FormatMessage_DoesNotFallbackToLatencyForWarningDpcBelowThreshold()
    {
        var registry = new DriverRegistry();
        var driverIndex = registry.Register("ndis.sys".AsSpan());
        var formatter = new DiagnosisMessageFormatter(registry);

        var message = formatter.FormatMessage(
            new DiagnosisEntry(DiagnosisLevel.Warning, 100L, DiagnosisTriggerKind.Dpc, 1D, driverIndex)
        );

        await Assert
            .That(message)
            .IsEqualTo("Warning - top DPC driver ndis.sys reached 1 us. Monitor the system for sustained spikes.");
    }

    [Test]
    public async Task FormatMessage_ThrowsForUnknownTriggerKind()
    {
        var formatter = new DiagnosisMessageFormatter(new DriverRegistry());

        await Assert
            .That(() =>
                formatter.FormatMessage(
                    new DiagnosisEntry(DiagnosisLevel.Warning, 100L, (DiagnosisTriggerKind)99, 1250D)
                )
            )
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task FormatMessage_UsesInjectedFormatterForCustomTrigger()
    {
        var formatter = new DiagnosisMessageFormatter(
            new DriverRegistry(),
            new Dictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>>
            {
                [(DiagnosisTriggerKind)99] = static _ => "Custom diagnosis stream triggered.",
            }
        );

        var message = formatter.FormatMessage(
            new DiagnosisEntry(DiagnosisLevel.Warning, 100L, (DiagnosisTriggerKind)99, 1250D)
        );

        await Assert.That(message).IsEqualTo("Custom diagnosis stream triggered.");
    }

    [Test]
    public async Task TryCreateDiagnosis_DetectsCriticalDpcDriverRegardlessOfInputOrder()
    {
        var registry = new DriverRegistry();
        var evaluator = CreateEvaluator();
        var worstIndex = registry.Register("intelppm.sys".AsSpan());
        var otherIndex = registry.Register("acpi.sys".AsSpan());

        // Worst driver is at index 1, not index 0 — intentionally unsorted.
        var samples = new List<DpcSample>
        {
            new DpcSample(otherIndex, 100D, 0.1D, 0.01D, 1L, 1L, 0L, 0L, 0L, 98L),
            new DpcSample(worstIndex, 1200D, 1.2D, 0.12D, 1L, 0L, 0L, 1L, 0L, 99L),
        };

        var created = evaluator.TryCreateDiagnosis(DiagnosisInput.ForDpc(samples), out var entry);

        await Assert.That(created).IsTrue();
        await Assert.That(entry.Level).IsEqualTo(DiagnosisLevel.Critical);
        await Assert.That(entry.DriverIndex).IsEqualTo(worstIndex);
    }

    [Test]
    public async Task TryCreateDiagnosis_ReturnsWarningForHighDriverExecution()
    {
        var evaluator = CreateEvaluator();
        var samples = new List<DpcSample>
        {
            new DpcSample(1, 500D, 0.5D, 0.05D, 1L, 0L, 1L, 0L, 0L, 98L),
            new DpcSample(2, 750D, 0.75D, 0.07D, 1L, 0L, 0L, 1L, 0L, 99L),
        };

        var created = evaluator.TryCreateDiagnosis(DiagnosisInput.ForDpc(samples), out var entry);

        await Assert.That(created).IsTrue();
        await Assert.That(entry.Level).IsEqualTo(DiagnosisLevel.Warning);
        await Assert.That(entry.ObservedMicroseconds).IsEqualTo(750D);
        await Assert.That(entry.DriverIndex).IsEqualTo(2);
    }

    [Test]
    public async Task FormatMessage_UsesExpectedWarningText()
    {
        var formatter = new DiagnosisMessageFormatter(new DriverRegistry());

        var message = formatter.FormatMessage(
            new DiagnosisEntry(DiagnosisLevel.Warning, 100L, DiagnosisTriggerKind.Latency, 1250D)
        );

        await Assert
            .That(message)
            .IsEqualTo("Warning - elevated interrupt latency 1250 us. Monitor the system for sustained spikes.");
    }

    private static DiagnosisEvaluator CreateEvaluator()
    {
        var thresholds = new DiagnosisThresholds();
        return new DiagnosisEvaluator([new HighLatencyRule(thresholds), new HighDpcDurationRule(thresholds)]);
    }
}
