using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public sealed class DiagnosisMonitor : IDiagnosisMonitor
{
    private readonly IDiagnosisEvaluator _diagnosisEvaluator;
    private readonly Subject<DiagnosisEntry> _diagnosisSubject = new();
    private readonly IDisposable _latencySubscription;
    private readonly IDisposable _dpcSubscription;

    public DiagnosisMonitor(
        IDiagnosisEvaluator diagnosisEvaluator,
        Observable<InterruptLatencySample> interruptLatency,
        Observable<IReadOnlyList<DpcSample>> dpcSamples
    )
    {
        _diagnosisEvaluator = diagnosisEvaluator;
        Diagnosis = _diagnosisSubject;

        _latencySubscription = interruptLatency.Subscribe(OnLatency);
        _dpcSubscription = dpcSamples.Subscribe(OnDpcSamples);
    }

    public Observable<DiagnosisEntry> Diagnosis { get; }

    public void PublishHealthyState() =>
        _diagnosisSubject.OnNext(new DiagnosisEntry(DiagnosisLevel.Ok, 0L, DiagnosisTriggerKind.Healthy));

    private void OnLatency(InterruptLatencySample sample)
    {
        if (_diagnosisEvaluator.TryCreateLatencyDiagnosis(sample, out var diagnosis))
        {
            _diagnosisSubject.OnNext(diagnosis);
        }
    }

    private void OnDpcSamples(IReadOnlyList<DpcSample> samples)
    {
        var timestampQpc = ResolveTimestamp(samples);
        if (_diagnosisEvaluator.TryCreateDpcDiagnosis(samples, timestampQpc, out var diagnosis))
        {
            _diagnosisSubject.OnNext(diagnosis);
        }
    }

    private static long ResolveTimestamp(IReadOnlyList<DpcSample> samples)
    {
        var timestampQpc = 0L;
        for (var index = 0; index < samples.Count; index++)
        {
            timestampQpc = Math.Max(timestampQpc, samples[index].TimestampQpc);
        }

        return timestampQpc;
    }

    public void Dispose()
    {
        _latencySubscription.Dispose();
        _dpcSubscription.Dispose();
        _diagnosisSubject.OnCompleted();
    }
}
