using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public sealed class DiagnosisMonitor : IDiagnosisMonitor
{
    private readonly Subject<DiagnosisEntry> _diagnosisSubject = new();
    private readonly IDisposable _diagnosisSubscription;

    public DiagnosisMonitor(Observable<DiagnosisEntry> diagnosis)
    {
        Diagnosis = _diagnosisSubject;
        _diagnosisSubscription = diagnosis.Subscribe(
            _diagnosisSubject,
            static (entry, subject) => subject.OnNext(entry)
        );
    }

    public Observable<DiagnosisEntry> Diagnosis { get; }

    public void PublishHealthyState() =>
        _diagnosisSubject.OnNext(new DiagnosisEntry(DiagnosisLevel.Ok, 0L, DiagnosisTriggerKind.Healthy));

    public void Dispose()
    {
        _diagnosisSubscription.Dispose();
        _diagnosisSubject.OnCompleted();
    }
}
