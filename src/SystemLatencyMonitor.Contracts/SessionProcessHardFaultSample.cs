namespace SystemLatencyMonitor.Contracts;

public readonly record struct SessionProcessHardFaultSample(
    int Pid,
    string ProcessName,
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
