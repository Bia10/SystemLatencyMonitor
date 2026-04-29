using SystemLatencyMonitor.Analysis.Diagnosis.Rules;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public sealed class DiagnosisEvaluator : IDiagnosisEvaluator
{
    private readonly IReadOnlyList<IDiagnosisRule> _rules;

    public DiagnosisEvaluator(IReadOnlyList<IDiagnosisRule> rules)
    {
        _rules = rules;
    }

    public bool TryCreateDiagnosis(in DiagnosisInput input, out DiagnosisEntry entry) => TryEvaluate(input, out entry);

    private bool TryEvaluate(in DiagnosisInput input, out DiagnosisEntry entry)
    {
        for (var i = 0; i < _rules.Count; i++)
        {
            if (_rules[i].Evaluate(input) is { } diagnosis)
            {
                entry = diagnosis;
                return true;
            }
        }

        entry = default;
        return false;
    }
}
