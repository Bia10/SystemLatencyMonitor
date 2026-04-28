namespace SystemLatencyMonitor.Domain;

public readonly record struct InterruptLatencySample(
    double CurrentMicroseconds,
    double PeakMicroseconds,
    long TimestampQpc
);

public readonly record struct DpcSample(
    int DriverIndex,
    double HighestExecutionMicroseconds,
    double TotalExecutionMilliseconds,
    double TotalPercent,
    long DpcCount,
    long DpcCountBelow250us,
    long DpcCount250to500us,
    long DpcCount500to999us,
    long DpcCount1000usPlus,
    long TimestampQpc
);

public readonly record struct IsrSample(
    int DriverIndex,
    double HighestExecutionMicroseconds,
    double TotalExecutionMilliseconds,
    double TotalPercent,
    long IsrCount,
    long IsrCountBelow250us,
    long IsrCount250to500us,
    long IsrCount500to999us,
    long IsrCount1000usPlus
);

public enum InterruptEventKind : byte
{
    Dpc,
    Isr,
}

public readonly record struct InterruptEventSample(
    InterruptEventKind Kind,
    int DriverIndex,
    ulong RoutineAddress,
    byte CpuIndex,
    double DurationMicroseconds,
    long TimestampQpc
);

public readonly record struct ProcessMemorySnapshot(
    int Pid,
    int ProcessNameIndex,
    ulong WorkingSetBytes,
    ulong PagefileUsageBytes,
    ulong PrivateBytes
);

public readonly record struct ProcessHardFaultSample(
    int Pid,
    int ProcessNameIndex,
    long HardFaultCount,
    double FaultsPerSecond,
    double TotalStallMilliseconds,
    double AverageStallMilliseconds,
    double PeakStallMilliseconds,
    double StallSharePercent,
    double WindowOverheadPercent,
    ulong ReadBytes,
    ulong WorkingSetBytes,
    ulong PagefileUsageBytes,
    ulong PrivateBytes,
    string? LatestFileName = null
);

public readonly record struct ProcessSoftFaultSample(
    int Pid,
    int ProcessNameIndex,
    long SoftFaultCount,
    double FaultsPerSecond,
    long TransitionFaultCount,
    long DemandZeroFaultCount,
    long CopyOnWriteFaultCount,
    long GuardPageFaultCount,
    ulong WorkingSetBytes,
    ulong PagefileUsageBytes,
    ulong PrivateBytes
);

public enum DiagnosisLevel : byte
{
    Ok,
    Warning,
    Critical,
}

public enum DiagnosisTriggerKind : byte
{
    Healthy,
    Latency,
    Dpc,
}

public readonly record struct DiagnosisEntry(
    DiagnosisLevel Level,
    long TimestampQpc,
    DiagnosisTriggerKind Trigger,
    double ObservedMicroseconds = 0D,
    int DriverIndex = -1
);
