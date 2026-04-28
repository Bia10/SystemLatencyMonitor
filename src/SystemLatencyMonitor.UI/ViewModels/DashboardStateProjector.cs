using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Accumulates per-frame interrupt and hard-fault statistics for the dashboard summary.
/// Interrupt event accumulation runs on the chunk-emission thread; hard-fault state and the
/// stalling-process tracker may be called from either the chunk thread or the UI thread as
/// long as the caller serializes access (the R3 pipeline and Avalonia dispatcher do so by
/// design). Formatting helpers are pure and safe on any thread.
/// </summary>
public sealed class DashboardStateProjector
{
    private readonly Dictionary<int, StallingProcessSummaryState> _stallingProcessByPid = new();

    internal SessionDriverInfo? HighestIsrDriver { get; private set; }
    internal SessionDriverInfo? HighestDpcDriver { get; private set; }
    internal double PeakIsrUs { get; private set; }
    internal long TotalIsrCount { get; private set; }
    internal double TotalIsrMilliseconds { get; private set; }
    internal double PeakDpcUs { get; private set; }
    internal long TotalDpcCount { get; private set; }
    internal double TotalDpcMilliseconds { get; private set; }
    internal double LatestActiveHardFaultWindowStallMs { get; private set; }
    internal StallingProcessSummaryState MostStallingProcess { get; private set; }

    internal void ApplyIsrEvent(SessionInterruptEvent ev)
    {
        if (ev.DurationMicroseconds >= PeakIsrUs)
        {
            HighestIsrDriver = ev.Driver;
        }

        PeakIsrUs = Math.Max(PeakIsrUs, ev.DurationMicroseconds);
        TotalIsrCount++;
        TotalIsrMilliseconds += ev.DurationMicroseconds / 1000D;
    }

    internal void ApplyDpcEvent(SessionInterruptEvent ev)
    {
        if (ev.DurationMicroseconds >= PeakDpcUs)
        {
            HighestDpcDriver = ev.Driver;
        }

        PeakDpcUs = Math.Max(PeakDpcUs, ev.DurationMicroseconds);
        TotalDpcCount++;
        TotalDpcMilliseconds += ev.DurationMicroseconds / 1000D;
    }

    internal HardFaultAccumulation AccumulateHardFaultSamples(IReadOnlyList<SessionProcessHardFaultSample> samples)
    {
        var totalStallMs = 0D;
        long totalFaultCount = 0;
        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            totalStallMs += sample.TotalStallMilliseconds;
            totalFaultCount += sample.HardFaultCount;
            UpdateMostStallingProcess(sample);
        }

        return new HardFaultAccumulation(totalStallMs, totalFaultCount);
    }

    internal void UpdateLatestActiveHardFaultWindow(double stallMs)
    {
        if (stallMs > 0D)
        {
            LatestActiveHardFaultWindowStallMs = stallMs;
        }
    }

    internal string FormatIsrRoutineSummary() => FormatInterruptRoutineSummary("ISR", HighestIsrDriver);

    internal string FormatDpcRoutineSummary() => FormatInterruptRoutineSummary("DPC", HighestDpcDriver);

    internal string FormatIsrTrendDetail(double latestUs, string windowPeakText) =>
        $"{TotalIsrCount:N0} ISR events observed. Latest {latestUs:N3} us. Window peak {windowPeakText}. Session peak {PeakIsrUs:N3} us. Total {TotalIsrMilliseconds:N3} ms.";

    internal string FormatDpcTrendDetail(double latestUs, string windowPeakText) =>
        $"{TotalDpcCount:N0} DPC events observed. Latest {latestUs:N3} us. Window peak {windowPeakText}. Session peak {PeakDpcUs:N3} us. Total {TotalDpcMilliseconds:N3} ms.";

    internal string FormatHardFaultWindowText(double peakWindowStallMs) =>
        $"Latest active window {LatestActiveHardFaultWindowStallMs:N3} ms. Peak window {peakWindowStallMs:N3} ms.";

    internal string FormatMostStallingProcessName()
    {
        var state = MostStallingProcess;
        if (!state.HasValue)
        {
            return "Waiting for process-attributed hard-fault activity.";
        }

        return state.Pid < 0 ? state.ProcessName : $"{state.ProcessName} (PID {state.Pid:N0})";
    }

    internal string FormatMostStallingProcessDetails()
    {
        var state = MostStallingProcess;
        if (!state.HasValue)
        {
            return "The summary will pin the process with the highest accumulated hard-fault stall once attributed hard faults arrive.";
        }

        return $"Session stall {state.SessionTotalStallMilliseconds:N3} ms across {state.SessionHardFaultCount:N0} hard faults. Working set {FormatMegabytes(state.WorkingSetBytes)} MB, private {FormatMegabytes(state.PrivateBytes)} MB, pagefile {FormatMegabytes(state.PagefileBytes)} MB. Executable description is unavailable from the current process snapshot pipeline.";
    }

    private void UpdateMostStallingProcess(SessionProcessHardFaultSample sample)
    {
        _stallingProcessByPid.TryGetValue(sample.Pid, out var existing);
        var candidate = new StallingProcessSummaryState(
            sample.Pid,
            sample.ProcessName,
            existing.SessionTotalStallMilliseconds + sample.TotalStallMilliseconds,
            existing.SessionHardFaultCount + sample.HardFaultCount,
            sample.WorkingSetBytes,
            sample.PrivateBytes,
            sample.PagefileUsageBytes
        );
        _stallingProcessByPid[sample.Pid] = candidate;

        if (
            MostStallingProcess.HasValue
            && candidate.SessionTotalStallMilliseconds < MostStallingProcess.SessionTotalStallMilliseconds
        )
        {
            return;
        }

        if (
            MostStallingProcess.HasValue
            && Math.Abs(candidate.SessionTotalStallMilliseconds - MostStallingProcess.SessionTotalStallMilliseconds)
                <= 5e-4D
            && candidate.SessionHardFaultCount <= MostStallingProcess.SessionHardFaultCount
        )
        {
            return;
        }

        MostStallingProcess = candidate;
    }

    private static string FormatInterruptRoutineSummary(string kind, SessionDriverInfo? driver)
    {
        if (driver is not { } value || string.IsNullOrWhiteSpace(value.Name))
        {
            return $"Waiting for {kind} events.";
        }

        var description = string.IsNullOrWhiteSpace(value.Description) ? string.Empty : $" - {value.Description}";
        var company = string.IsNullOrWhiteSpace(value.CompanyName) ? string.Empty : $", {value.CompanyName}";
        return $"{value.Name}{description}{company}";
    }

    private static string FormatMegabytes(ulong bytes) => UiDriverFormatting.FormatMegabytes(bytes);
}

internal readonly record struct HardFaultAccumulation(double TotalStallMs, long TotalFaultCount);

internal readonly record struct StallingProcessSummaryState(
    int Pid,
    string ProcessName,
    double SessionTotalStallMilliseconds,
    long SessionHardFaultCount,
    ulong WorkingSetBytes,
    ulong PrivateBytes,
    ulong PagefileBytes
)
{
    public bool HasValue => !string.IsNullOrWhiteSpace(ProcessName);
}
