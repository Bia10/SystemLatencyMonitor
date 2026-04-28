using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public sealed class DiagnosisThresholds
{
    public double CriticalLatencyUs { get; init; } = 2000D;

    public double WarningLatencyUs { get; init; } = InterruptThresholds.Warning1000Us;

    public double WarningDpcUs { get; init; } = InterruptThresholds.Warning500Us;

    public double CriticalDpcUs { get; init; } = InterruptThresholds.Warning1000Us;
}
