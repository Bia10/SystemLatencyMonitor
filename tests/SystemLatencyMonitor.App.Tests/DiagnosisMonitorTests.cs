using R3;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Tests;

public sealed class DiagnosisMonitorTests
{
    [Test]
    public async Task PublishHealthyState_EmitsOkDiagnosis()
    {
        using var latency = new Subject<InterruptLatencySample>();
        using var dpc = new Subject<IReadOnlyList<DpcSample>>();
        using var monitor = new DiagnosisMonitor(new StubDiagnosisEvaluator(), latency, dpc);
        var entries = new List<DiagnosisEntry>();
        using var subscription = monitor.Diagnosis.Subscribe(entries.Add);

        monitor.PublishHealthyState();

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Level).IsEqualTo(DiagnosisLevel.Ok);
        await Assert.That(entries[0].TimestampQpc).IsEqualTo(0L);
        await Assert.That(entries[0].Trigger).IsEqualTo(DiagnosisTriggerKind.Healthy);
    }

    [Test]
    public async Task DpcSamples_UseLatestDpcTimestampForDiagnosis()
    {
        using var latency = new Subject<InterruptLatencySample>();
        using var dpc = new Subject<IReadOnlyList<DpcSample>>();
        var evaluator = new RecordingDiagnosisEvaluator();
        using var monitor = new DiagnosisMonitor(evaluator, latency, dpc);
        var entries = new List<DiagnosisEntry>();
        using var subscription = monitor.Diagnosis.Subscribe(entries.Add);

        latency.OnNext(new InterruptLatencySample(250D, 250D, 42L));
        dpc.OnNext([
            new DpcSample(3, 700D, 1.5D, 0.15D, 4L, 2L, 1L, 0L, 1L, 84L),
            new DpcSample(4, 650D, 1.0D, 0.10D, 2L, 1L, 1L, 0L, 0L, 63L),
        ]);

        await Assert.That(evaluator.LastDpcTimestamp).IsEqualTo(84L);
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Level).IsEqualTo(DiagnosisLevel.Critical);
        await Assert.That(entries[0].TimestampQpc).IsEqualTo(84L);
    }

    private sealed class StubDiagnosisEvaluator : IDiagnosisEvaluator
    {
        public bool TryCreateLatencyDiagnosis(in InterruptLatencySample sample, out DiagnosisEntry entry)
        {
            entry = default;
            return false;
        }

        public bool TryCreateDpcDiagnosis(IReadOnlyList<DpcSample> samples, long timestampQpc, out DiagnosisEntry entry)
        {
            entry = default;
            return false;
        }
    }

    private sealed class RecordingDiagnosisEvaluator : IDiagnosisEvaluator
    {
        public long LastDpcTimestamp { get; private set; }

        public bool TryCreateLatencyDiagnosis(in InterruptLatencySample sample, out DiagnosisEntry entry)
        {
            entry = default;
            return false;
        }

        public bool TryCreateDpcDiagnosis(IReadOnlyList<DpcSample> samples, long timestampQpc, out DiagnosisEntry entry)
        {
            LastDpcTimestamp = timestampQpc;
            entry = new DiagnosisEntry(DiagnosisLevel.Critical, timestampQpc, DiagnosisTriggerKind.Dpc, 700D, 3);
            return true;
        }
    }
}
