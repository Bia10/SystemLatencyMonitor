using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public interface IDiagnosisRule
{
    DiagnosisEntry? Evaluate(in DiagnosisInput input);
}
