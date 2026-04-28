namespace SystemLatencyMonitor.Contracts;

public readonly record struct RawIsrEvent(
    ulong RoutineAddress,
    uint ElapsedQpcTicks,
    byte CpuIndex,
    long TimestampQpc,
    double DurationMicroseconds
);
