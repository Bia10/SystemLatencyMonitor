namespace SystemLatencyMonitor.Contracts;

public readonly record struct SessionProcessSoftFaultSample(
    int Pid,
    string ProcessName,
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
