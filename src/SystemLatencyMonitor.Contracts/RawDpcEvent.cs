namespace SystemLatencyMonitor.Contracts;

public readonly record struct RawDpcEvent(
    ulong RoutineAddress,
    uint ElapsedQpcTicks,
    byte CpuIndex,
    long TimestampQpc,
    double DurationMicroseconds
);
