using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis.Rules;

public sealed class HighDpcDurationRule : IDiagnosisRule
{
    private readonly DiagnosisThresholds _thresholds;

    public HighDpcDurationRule(DiagnosisThresholds thresholds)
    {
        _thresholds = thresholds;
    }

    public DiagnosisEntry? Evaluate(in DiagnosisInput input)
    {
        var samples = input.DpcSamples;
        if (samples is null)
        {
            return null;
        }

        var maxUs = 0D;
        var worstDriverIndex = -1;
        for (var i = 0; i < samples.Count; i++)
        {
            if (samples[i].HighestExecutionMicroseconds > maxUs)
            {
                maxUs = samples[i].HighestExecutionMicroseconds;
                worstDriverIndex = samples[i].DriverIndex;
            }
        }

        if (maxUs < _thresholds.WarningDpcUs)
        {
            return null;
        }

        return new DiagnosisEntry(
            maxUs >= _thresholds.CriticalDpcUs ? DiagnosisLevel.Critical : DiagnosisLevel.Warning,
            input.TimestampQpc,
            DiagnosisTriggerKind.Dpc,
            maxUs,
            worstDriverIndex
        );
    }
}
