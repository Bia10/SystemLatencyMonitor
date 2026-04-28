using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Services;

internal static class SessionSampleMapper
{
    public static SessionLatencySample MapLatencySample(InterruptLatencySample sample) =>
        new(sample.CurrentMicroseconds, sample.PeakMicroseconds, sample.TimestampQpc);

    public static SessionInterruptEvent MapInterruptEvent(InterruptEventSample sample, IDriverRegistry driverRegistry)
    {
        var driverInfo = driverRegistry.GetInfo(sample.DriverIndex);
        return new SessionInterruptEvent(
            MapInterruptKind(sample.Kind),
            new SessionDriverInfo(
                string.IsNullOrWhiteSpace(driverInfo.FileName) ? "unknown" : driverInfo.FileName,
                driverInfo.FileDescription,
                driverInfo.CompanyName,
                driverInfo.ProductVersion,
                driverInfo.FullPath,
                driverInfo.BaseAddress,
                driverInfo.ImageSize
            ),
            sample.RoutineAddress,
            sample.CpuIndex,
            sample.DurationMicroseconds,
            sample.TimestampQpc
        );
    }

    public static PooledReadOnlyList<SessionProcessHardFaultSample> MapHardFaults(
        IReadOnlyList<ProcessHardFaultSample> samples,
        IProcessNameRegistry processRegistry
    )
    {
        var mapped = new PooledReadOnlyList<SessionProcessHardFaultSample>(samples.Count);
        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            mapped[index] = new SessionProcessHardFaultSample(
                sample.Pid,
                ResolveProcessName(sample, processRegistry),
                sample.HardFaultCount,
                sample.FaultsPerSecond,
                sample.TotalStallMilliseconds,
                sample.AverageStallMilliseconds,
                sample.PeakStallMilliseconds,
                sample.StallSharePercent,
                sample.WindowOverheadPercent,
                sample.ReadBytes,
                sample.WorkingSetBytes,
                sample.PagefileUsageBytes,
                sample.PrivateBytes,
                sample.LatestFileName
            );
        }

        return mapped;
    }

    public static PooledReadOnlyList<SessionProcessSoftFaultSample> MapSoftFaults(
        IReadOnlyList<ProcessSoftFaultSample> samples,
        IProcessNameRegistry processRegistry
    )
    {
        var mapped = new PooledReadOnlyList<SessionProcessSoftFaultSample>(samples.Count);
        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            mapped[index] = new SessionProcessSoftFaultSample(
                sample.Pid,
                ResolveProcessName(sample.Pid, sample.ProcessNameIndex, processRegistry),
                sample.SoftFaultCount,
                sample.FaultsPerSecond,
                sample.TransitionFaultCount,
                sample.DemandZeroFaultCount,
                sample.CopyOnWriteFaultCount,
                sample.GuardPageFaultCount,
                sample.WorkingSetBytes,
                sample.PagefileUsageBytes,
                sample.PrivateBytes
            );
        }

        return mapped;
    }

    public static SessionDiagnosis MapDiagnosis(
        DiagnosisEntry diagnosis,
        IDiagnosisMessageFormatter diagnosisFormatter
    ) => new(MapDiagnosisLevel(diagnosis.Level), diagnosis.TimestampQpc, diagnosisFormatter.FormatMessage(diagnosis));

    private static string ResolveProcessName(ProcessHardFaultSample sample, IProcessNameRegistry processRegistry) =>
        ResolveProcessName(sample.Pid, sample.ProcessNameIndex, processRegistry);

    private static string ResolveProcessName(int pid, int processNameIndex, IProcessNameRegistry processRegistry)
    {
        if (pid < 0)
        {
            return "PID resolution failed";
        }

        if (processNameIndex < 0)
        {
            return $"PID {pid:N0}";
        }

        var name = processRegistry.GetNameString(processNameIndex);
        return string.IsNullOrWhiteSpace(name) ? $"PID {pid:N0}" : name;
    }

    private static SessionInterruptKind MapInterruptKind(InterruptEventKind kind) =>
        kind == InterruptEventKind.Dpc ? SessionInterruptKind.Dpc : SessionInterruptKind.Isr;

    private static SessionDiagnosisLevel MapDiagnosisLevel(DiagnosisLevel level) =>
        level switch
        {
            DiagnosisLevel.Warning => SessionDiagnosisLevel.Warning,
            DiagnosisLevel.Critical => SessionDiagnosisLevel.Critical,
            _ => SessionDiagnosisLevel.Ok,
        };
}
