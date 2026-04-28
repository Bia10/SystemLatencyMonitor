namespace SystemLatencyMonitor.Contracts;

public readonly record struct RawHardFaultEvent(
    uint ProcessId,
    uint ThreadId,
    double ElapsedMilliseconds,
    ulong ReadOffset,
    ulong VirtualAddress,
    ulong FileObjectKey,
    uint ByteCount,
    long TimestampQpc,
    string? FileName = null
);
