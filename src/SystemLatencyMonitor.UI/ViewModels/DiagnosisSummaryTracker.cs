using System.Diagnostics;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

public sealed class DiagnosisSummaryTracker
{
    private readonly Queue<DiagnosisObservation> _observations = new();
    private readonly long _windowQpcTicks;
    private readonly string _windowLabel;

    public DiagnosisSummaryTracker(TimeSpan window)
    {
        _windowQpcTicks = Math.Max(1L, (long)Math.Round(window.TotalSeconds * Stopwatch.Frequency));
        _windowLabel = $"{window.TotalSeconds:N0} s";
    }

    public void Add(in SessionDiagnosis diagnosis)
    {
        if (diagnosis.Level == SessionDiagnosisLevel.Ok)
        {
            return;
        }

        _observations.Enqueue(new DiagnosisObservation(diagnosis.TimestampQpc, diagnosis.Level, diagnosis.Message));
    }

    internal DiagnosisSummarySnapshot CreateSnapshot(long currentTimestampQpc, string healthyMessage)
    {
        TrimExpired(currentTimestampQpc);

        if (_observations.Count == 0)
        {
            return new DiagnosisSummarySnapshot(
                SessionDiagnosisLevel.Ok,
                healthyMessage,
                $"Rolling {_windowLabel} analysis: no elevated interrupt diagnoses are active."
            );
        }

        var warningCount = 0;
        var criticalCount = 0;
        DiagnosisObservation highestSeverityObservation = default;
        foreach (var observation in _observations)
        {
            switch (observation.Level)
            {
                case SessionDiagnosisLevel.Warning:
                    warningCount++;
                    if (highestSeverityObservation.Level == SessionDiagnosisLevel.Ok)
                    {
                        highestSeverityObservation = observation;
                    }
                    break;

                case SessionDiagnosisLevel.Critical:
                    criticalCount++;
                    highestSeverityObservation = observation;
                    break;
            }
        }

        var summaryText =
            criticalCount > 0
                ? $"Rolling {_windowLabel} analysis: {criticalCount:N0} critical spikes and {warningCount:N0} warnings observed. The most severe recent diagnosis stays pinned until the window clears."
                : $"Rolling {_windowLabel} analysis: {warningCount:N0} warning spikes observed. The warning summary stays pinned until the window clears.";

        return new DiagnosisSummarySnapshot(
            highestSeverityObservation.Level,
            highestSeverityObservation.Message,
            summaryText
        );
    }

    private void TrimExpired(long currentTimestampQpc)
    {
        while (_observations.Count > 0 && currentTimestampQpc - _observations.Peek().TimestampQpc > _windowQpcTicks)
        {
            _observations.Dequeue();
        }
    }

    private readonly record struct DiagnosisObservation(long TimestampQpc, SessionDiagnosisLevel Level, string Message);
}

internal readonly record struct DiagnosisSummarySnapshot(
    SessionDiagnosisLevel Level,
    string Message,
    string WindowText
);
