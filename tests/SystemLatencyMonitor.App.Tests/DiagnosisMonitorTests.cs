using R3;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Tests;

public sealed class DiagnosisMonitorTests
{
    [Test]
    public async Task PublishHealthyState_EmitsOkDiagnosis()
    {
        using var diagnosis = new Subject<DiagnosisEntry>();
        using var monitor = new DiagnosisMonitor(diagnosis);
        var entries = new List<DiagnosisEntry>();
        using var subscription = monitor.Diagnosis.Subscribe(entries.Add);

        monitor.PublishHealthyState();

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Level).IsEqualTo(DiagnosisLevel.Ok);
        await Assert.That(entries[0].TimestampQpc).IsEqualTo(0L);
        await Assert.That(entries[0].Trigger).IsEqualTo(DiagnosisTriggerKind.Healthy);
    }

    [Test]
    public async Task Diagnosis_RebroadcastsIncomingEntries()
    {
        using var diagnosis = new Subject<DiagnosisEntry>();
        using var monitor = new DiagnosisMonitor(diagnosis);
        var entries = new List<DiagnosisEntry>();
        using var subscription = monitor.Diagnosis.Subscribe(entries.Add);

        diagnosis.OnNext(new DiagnosisEntry(DiagnosisLevel.Warning, 84L, DiagnosisTriggerKind.Dpc, 700D, 3));

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Level).IsEqualTo(DiagnosisLevel.Warning);
        await Assert.That(entries[0].TimestampQpc).IsEqualTo(84L);
    }
}
