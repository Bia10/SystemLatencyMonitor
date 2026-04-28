namespace SystemLatencyMonitor.Domain;

public static class InterruptThresholds
{
    // User-facing interrupt-execution buckets used across dashboard and diagnosis surfaces.
    public const double Warning250Us = 250D;
    public const double Warning500Us = 500D;
    public const double Warning1000Us = 1000D;

    // Microsoft driver guidance for routine execution time. These are intentionally stricter than
    // the dashboard investigation thresholds above and should not be mapped 1:1 to user-facing
    // per-core utilization alarm colors.
    public const double RecommendedMaxIsrRoutineUs = 25D;
    public const double RecommendedMaxDpcRoutineUs = 100D;

    // User-facing per-core interrupt burden conventions expressed as the share of one CPU core
    // spent in ISR/DPC work during a published CPU-card window.
    public const double CpuWindowLowUtilizationPercent = 1D;
    public const double CpuWindowMediumUtilizationPercent = 3D;
    public const double CpuWindowHighUtilizationPercent = 10D;
}
