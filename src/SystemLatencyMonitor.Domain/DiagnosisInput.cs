using System.Diagnostics.CodeAnalysis;

namespace SystemLatencyMonitor.Domain;

public enum DiagnosisInputKind
{
    Unknown = 0,
    Latency = 1,
    Dpc = 2,
}

public readonly record struct DiagnosisInput
{
    private readonly InterruptLatencySample _latencySample;
    private readonly IReadOnlyList<DpcSample>? _dpcSamples;

    private DiagnosisInput(
        DiagnosisInputKind kind,
        InterruptLatencySample latencySample,
        IReadOnlyList<DpcSample>? dpcSamples,
        long timestampQpc
    )
    {
        Kind = kind;
        _latencySample = latencySample;
        _dpcSamples = dpcSamples;
        TimestampQpc = timestampQpc;
    }

    public DiagnosisInputKind Kind { get; }

    public long TimestampQpc { get; }

    public static DiagnosisInput ForLatency(in InterruptLatencySample sample) =>
        new(DiagnosisInputKind.Latency, sample, null, sample.TimestampQpc);

    public static DiagnosisInput ForDpc(IReadOnlyList<DpcSample> samples)
    {
        var timestampQpc = 0L;
        for (var index = 0; index < samples.Count; index++)
        {
            timestampQpc = Math.Max(timestampQpc, samples[index].TimestampQpc);
        }

        return new(DiagnosisInputKind.Dpc, default, samples, timestampQpc);
    }

    public bool TryGetLatencySample(out InterruptLatencySample sample)
    {
        if (Kind == DiagnosisInputKind.Latency)
        {
            sample = _latencySample;
            return true;
        }

        sample = default;
        return false;
    }

    public bool TryGetDpcSamples([NotNullWhen(true)] out IReadOnlyList<DpcSample>? samples)
    {
        if (Kind == DiagnosisInputKind.Dpc && _dpcSamples is not null)
        {
            samples = _dpcSamples;
            return true;
        }

        samples = null;
        return false;
    }
}
