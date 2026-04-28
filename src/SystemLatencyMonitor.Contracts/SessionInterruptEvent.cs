namespace SystemLatencyMonitor.Contracts;

public readonly record struct SessionInterruptEvent(
    SessionInterruptKind Kind,
    SessionDriverInfo Driver,
    ulong RoutineAddress,
    byte CpuIndex,
    double DurationMicroseconds,
    long TimestampQpc
);
