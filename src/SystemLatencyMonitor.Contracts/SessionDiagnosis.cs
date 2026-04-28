namespace SystemLatencyMonitor.Contracts;

public readonly record struct SessionDiagnosis(SessionDiagnosisLevel Level, long TimestampQpc, string Message);
