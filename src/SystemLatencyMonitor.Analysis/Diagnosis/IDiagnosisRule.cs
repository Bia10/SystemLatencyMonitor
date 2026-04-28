using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public interface IDiagnosisRule
{
    DiagnosisEntry? Evaluate(in DiagnosisInput input);
}

public readonly record struct DiagnosisInput(
    InterruptLatencySample? LatencySample,
    IReadOnlyList<DpcSample>? DpcSamples,
    long TimestampQpc
)
{
    public static DiagnosisInput ForLatency(in InterruptLatencySample sample) => new(sample, null, sample.TimestampQpc);

    public static DiagnosisInput ForDpc(IReadOnlyList<DpcSample> samples, long timestampQpc) =>
        new(null, samples, timestampQpc);
}
