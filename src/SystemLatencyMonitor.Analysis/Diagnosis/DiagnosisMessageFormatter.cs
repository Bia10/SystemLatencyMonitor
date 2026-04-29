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

    private readonly IDriverRegistry _registry;
    private readonly IReadOnlyDictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>> _formatters;

    public DiagnosisMessageFormatter(
        IDriverRegistry registry,
        IReadOnlyDictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>>? triggerFormatters = null
    )
    {
        _registry = registry;
        _formatters = BuildFormatters(triggerFormatters);
    }

    private IReadOnlyDictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>> BuildFormatters(
        IReadOnlyDictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>>? triggerFormatters
    )
    {
        var formatters = new Dictionary<DiagnosisTriggerKind, Func<DiagnosisEntry, string>>
        {
            [DiagnosisTriggerKind.Healthy] = HealthyFormatter,
            [DiagnosisTriggerKind.Latency] = FormatLatencyTrigger,
            [DiagnosisTriggerKind.Dpc] = FormatDpcTrigger,
        };

        if (triggerFormatters is not null)
        {
            foreach (var pair in triggerFormatters)
            {
                formatters[pair.Key] = pair.Value;
            }
        }

        return formatters;
    }

    public string FormatMessage(in DiagnosisEntry entry)
    {
        if (_formatters.TryGetValue(entry.Trigger, out var formatter))
        {
            return formatter(entry);
        }

        throw new ArgumentOutOfRangeException(
            nameof(entry),
            entry.Trigger,
            "No formatter registered for this trigger kind."
        );
    }

    private string FormatDpcTrigger(DiagnosisEntry entry) =>
        entry.Level switch
        {
            DiagnosisLevel.Critical => FormatDpcMessage(
                entry.DriverIndex,
                entry.ObservedMicroseconds,
                isCritical: true
            ),
            DiagnosisLevel.Warning => FormatDpcMessage(
                entry.DriverIndex,
                entry.ObservedMicroseconds,
                isCritical: false
            ),
            DiagnosisLevel.Ok => HealthyFormatter(entry),
            _ => throw new ArgumentOutOfRangeException(nameof(entry), entry.Level, null),
        };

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
            builder.Append(driverIndex >= 0 ? _registry.GetInfo(driverIndex).FileName : "unknown");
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
