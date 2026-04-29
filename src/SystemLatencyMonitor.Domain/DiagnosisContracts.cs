using R3;

namespace SystemLatencyMonitor.Domain;

public interface IDiagnosisEvaluator
{
    bool TryCreateDiagnosis(in DiagnosisInput input, out DiagnosisEntry entry);
}

public interface IDiagnosisMessageFormatter
{
    string FormatMessage(in DiagnosisEntry entry);
}

public interface IDiagnosisSource
{
    Observable<DiagnosisEntry> Diagnosis { get; }
}

public interface IDiagnosisMonitor : IDiagnosisSource, IDisposable
{
    void PublishHealthyState();
}
