namespace SystemLatencyMonitor.Contracts;

public readonly record struct SessionLatencySample(
    double CurrentMicroseconds,
    double PeakMicroseconds,
    long TimestampQpc
);
