using R3;

namespace SystemLatencyMonitor.Domain;

public interface IDiagnosisEvaluator
{
    bool TryCreateLatencyDiagnosis(in InterruptLatencySample sample, out DiagnosisEntry entry);

    bool TryCreateDpcDiagnosis(IReadOnlyList<DpcSample> samples, long timestampQpc, out DiagnosisEntry entry);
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
