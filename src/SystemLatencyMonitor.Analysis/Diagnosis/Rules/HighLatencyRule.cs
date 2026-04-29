using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis.Rules;

public sealed class HighLatencyRule : IDiagnosisRule
{
    private readonly DiagnosisThresholds _thresholds;

    public HighLatencyRule(DiagnosisThresholds thresholds)
    {
        _thresholds = thresholds;
    }

    public DiagnosisEntry? Evaluate(in DiagnosisInput input)
    {
        if (!input.TryGetLatencySample(out var sample))
        {
            return null;
        }

        if (sample.PeakMicroseconds < _thresholds.WarningLatencyUs)
        {
            return null;
        }

        return new DiagnosisEntry(
            sample.PeakMicroseconds >= _thresholds.CriticalLatencyUs ? DiagnosisLevel.Critical : DiagnosisLevel.Warning,
            sample.TimestampQpc,
            DiagnosisTriggerKind.Latency,
            sample.PeakMicroseconds
        );
    }
}
