using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Domain.Tests;

public sealed class DiagnosisInputTests
{
    [Test]
    public async Task ForLatency_ExposesLatencyOnly()
    {
        var sample = new InterruptLatencySample(1200D, 1200D, 42L);
        var input = DiagnosisInput.ForLatency(sample);

        var hasLatency = input.TryGetLatencySample(out var resolvedSample);
        var hasDpc = input.TryGetDpcSamples(out var dpcSamples);

        await Assert.That(input.Kind).IsEqualTo(DiagnosisInputKind.Latency);
        await Assert.That(hasLatency).IsTrue();
        await Assert.That(resolvedSample).IsEqualTo(sample);
        await Assert.That(hasDpc).IsFalse();
        await Assert.That(dpcSamples).IsNull();
    }

    [Test]
    public async Task ForDpc_ExposesDpcOnlyAndTracksLatestTimestamp()
    {
        IReadOnlyList<DpcSample> samples =
        [
            new DpcSample(1, 700D, 1.5D, 0.15D, 4L, 2L, 1L, 0L, 1L, 84L),
            new DpcSample(2, 650D, 1.0D, 0.10D, 2L, 1L, 1L, 0L, 0L, 63L),
        ];

        var input = DiagnosisInput.ForDpc(samples);

        var hasLatency = input.TryGetLatencySample(out _);
        var hasDpc = input.TryGetDpcSamples(out var resolvedSamples);

        await Assert.That(input.Kind).IsEqualTo(DiagnosisInputKind.Dpc);
        await Assert.That(hasLatency).IsFalse();
        await Assert.That(hasDpc).IsTrue();
        await Assert.That(ReferenceEquals(resolvedSamples, samples)).IsTrue();
        await Assert.That(input.TimestampQpc).IsEqualTo(84L);
    }
}
