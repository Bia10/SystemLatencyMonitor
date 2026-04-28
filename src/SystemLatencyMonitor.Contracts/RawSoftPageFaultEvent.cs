namespace SystemLatencyMonitor.Contracts;

public readonly record struct RawSoftPageFaultEvent(
    uint ProcessId,
    uint ThreadId,
    SoftPageFaultKind Kind,
    ulong VirtualAddress,
    ulong ProgramCounter,
    long TimestampQpc
);
