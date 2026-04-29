using R3;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Tests;

public sealed class DiagnosisStreamsTests
{
    [Test]
    public async Task From_UsesInputFactoryTimestampForDiagnosis()
    {
        using var dpc = new Subject<IReadOnlyList<DpcSample>>();
        var evaluator = new RecordingDiagnosisEvaluator();
        var entries = new List<DiagnosisEntry>();
        using var subscription = DiagnosisStreams
            .From(evaluator, dpc, static samples => DiagnosisInput.ForDpc(samples))
            .Subscribe(entries.Add);

        dpc.OnNext([
            new DpcSample(3, 700D, 1.5D, 0.15D, 4L, 2L, 1L, 0L, 1L, 84L),
            new DpcSample(4, 650D, 1.0D, 0.10D, 2L, 1L, 1L, 0L, 0L, 63L),
        ]);

        await Assert.That(evaluator.LastDpcTimestamp).IsEqualTo(84L);
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Level).IsEqualTo(DiagnosisLevel.Critical);
        await Assert.That(entries[0].TimestampQpc).IsEqualTo(84L);
    }

    private sealed class RecordingDiagnosisEvaluator : IDiagnosisEvaluator
    {
        public long LastDpcTimestamp { get; private set; }

        public bool TryCreateDiagnosis(in DiagnosisInput input, out DiagnosisEntry entry)
        {
            if (!input.TryGetDpcSamples(out _))
            {
                throw new InvalidOperationException("Expected DPC diagnosis input.");
            }

            LastDpcTimestamp = input.TimestampQpc;
            entry = new DiagnosisEntry(DiagnosisLevel.Critical, input.TimestampQpc, DiagnosisTriggerKind.Dpc, 700D, 3);
            return true;
        }
    }
}
