using System.Diagnostics;
using System.Runtime.CompilerServices;
using Bia.ValueBuffers;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public sealed class DiagnosisMessageFormatter : IDiagnosisMessageFormatter
{
    private const int MaxMessageLength = 160;
    private static readonly Func<DiagnosisEntry, string> HealthyFormatter = static _ =>
        "System latency is within expected bounds.";

    private readonly DiagnosisThresholds _thresholds;
    private readonly DriverRegistry _registry;
    private readonly IReadOnlyDictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>> _formatters;

    public DiagnosisMessageFormatter(DriverRegistry registry, DiagnosisThresholds? thresholds = null)
    {
        _registry = registry;
        _thresholds = thresholds ?? new DiagnosisThresholds();
        _formatters = new Dictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>>
        {
            [DiagnosisTriggerKind.Healthy] = HealthyFormatter,
            [DiagnosisTriggerKind.Latency] = FormatLatencyTrigger,
            [DiagnosisTriggerKind.Dpc] = FormatDpcTrigger,
        };
    }

    public string FormatMessage(in DiagnosisEntry entry)
    {
        if (_formatters.TryGetValue(entry.Trigger, out var formatter))
        {
            return formatter(entry);
        }

        return FormatLatencyTrigger(entry);
    }

    private string FormatDpcTrigger(DiagnosisEntry entry)
    {
        if (entry.ObservedMicroseconds < _thresholds.WarningDpcUs)
        {
            return FormatLatencyTrigger(entry);
        }

        return entry.Level switch
        {
            DiagnosisLevel.Critical when entry.ObservedMicroseconds >= _thresholds.CriticalDpcUs => FormatDpcMessage(
                entry.DriverIndex,
                entry.ObservedMicroseconds,
                isCritical: true
            ),
            DiagnosisLevel.Warning => FormatDpcMessage(
                entry.DriverIndex,
                entry.ObservedMicroseconds,
                isCritical: false
            ),
            _ => FormatLatencyTrigger(entry),
        };
    }

    private static string FormatLatencyTrigger(DiagnosisEntry entry) =>
        entry.Level switch
        {
            DiagnosisLevel.Critical => FormatLatencyMessage(entry.ObservedMicroseconds, isCritical: true),
            DiagnosisLevel.Warning => FormatLatencyMessage(entry.ObservedMicroseconds, isCritical: false),
            _ => HealthyFormatter(entry),
        };

    [SkipLocalsInit]
    private string FormatDpcMessage(int driverIndex, double peakMicroseconds, bool isCritical)
    {
        Span<char> buffer = stackalloc char[MaxMessageLength];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append(isCritical ? "CRITICAL - top DPC driver " : "Warning - top DPC driver ");
            builder.Append(driverIndex >= 0 ? _registry.GetNameString(driverIndex) : "unknown");
            builder.Append(" reached ");
            builder.Append(peakMicroseconds, "F0");
            builder.Append(isCritical ? " us." : " us. Monitor the system for sustained spikes.");
            Debug.Assert(
                builder.Length <= MaxMessageLength,
                $"Diagnosis message exceeded {MaxMessageLength} characters."
            );
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    [SkipLocalsInit]
    private static string FormatLatencyMessage(double peakMicroseconds, bool isCritical)
    {
        Span<char> buffer = stackalloc char[MaxMessageLength];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append(isCritical ? "CRITICAL - peak interrupt latency " : "Warning - elevated interrupt latency ");
            builder.Append(peakMicroseconds, "F0");
            builder.Append(
                isCritical ? " us. Real-time workloads will drop out." : " us. Monitor the system for sustained spikes."
            );
            Debug.Assert(
                builder.Length <= MaxMessageLength,
                $"Diagnosis message exceeded {MaxMessageLength} characters."
            );
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }
}
