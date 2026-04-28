using System.Runtime.CompilerServices;
using Bia.ValueBuffers;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

public sealed class DriverSelectionCoordinator
{
    private PinnedInterruptEvent _pinnedEvent = new(-1, string.Empty, string.Empty, default, default);
    private long _selectedEventSequenceId = -1;

    internal EventSelectionState RecordSelectedEvent(InterruptEventRowViewModel row)
    {
        _selectedEventSequenceId = row.SequenceId;
        _pinnedEvent = row.ToPinnedEvent();
        return CreateEventSelection(row);
    }

    internal EventSelectionState ReconcileRecentEvents(IReadOnlyList<InterruptEventRowViewModel> recentRows)
    {
        if (_selectedEventSequenceId < 0)
        {
            return EventSelectionState.None;
        }

        for (var index = 0; index < recentRows.Count; index++)
        {
            var row = recentRows[index];
            if (row.SequenceId != _selectedEventSequenceId)
            {
                continue;
            }

            _pinnedEvent = row.ToPinnedEvent();
            return CreateEventSelection(row);
        }

        return CreateEventSelection(null);
    }

    internal RowSelectionState CreateDpcSelection(DpcRowViewModel? row)
    {
        if (row is null)
        {
            return new(
                "DPC population analysis will appear after the first driver row.",
                "Select a DPC driver row to inspect its interrupt-time population and session counts.",
                Array.Empty<InterruptBucketDistributionViewModel>()
            );
        }

        return new(
            $"{row.Driver} DPC population",
            $"{row.Count:N0} DPC events this session. Peak {row.PeakUs} us, average {row.AverageUs} us, total {row.TotalMs} ms, share {row.TotalPercent}% of session DPC time.",
            CreateDistributionBuckets(
                row.Count,
                row.CountBelow250usValue,
                row.Count250to500usValue,
                row.Count500to999usValue,
                row.Count1000usPlusValue
            )
        );
    }

    internal RowSelectionState CreateIsrSelection(IsrRowViewModel? row)
    {
        if (row is null)
        {
            return new(
                "ISR population analysis will appear after the first driver row.",
                "Select an ISR driver row to inspect its interrupt-time population and session counts.",
                Array.Empty<InterruptBucketDistributionViewModel>()
            );
        }

        return new(
            $"{row.Driver} ISR population",
            $"{row.Count:N0} ISR events this session. Peak {row.PeakUs} us, average {row.AverageUs} us, total {row.TotalMs} ms, share {row.TotalPercent}% of session ISR time.",
            CreateDistributionBuckets(
                row.Count,
                row.CountBelow250usValue,
                row.Count250to500usValue,
                row.Count500to999usValue,
                row.Count1000usPlusValue
            )
        );
    }

    private EventSelectionState CreateEventSelection(InterruptEventRowViewModel? selectedEvent)
    {
        if (!_pinnedEvent.HasValue)
        {
            return EventSelectionState.None;
        }

        return new(
            selectedEvent,
            true,
            CreateEventHeadline(_pinnedEvent.Kind, _pinnedEvent.Driver, _pinnedEvent.Sample),
            CreateEventDetails(_pinnedEvent.DriverInfo, _pinnedEvent.Sample)
        );
    }

    private static IReadOnlyList<InterruptBucketDistributionViewModel> CreateDistributionBuckets(
        long totalCount,
        long below250us,
        long from250to500us,
        long from500to999us,
        long atOrAbove1000us
    ) =>
        [
            CreateDistributionBucket("<250 us", below250us, totalCount),
            CreateDistributionBucket("250-500 us", from250to500us, totalCount),
            CreateDistributionBucket("500-999 us", from500to999us, totalCount),
            CreateDistributionBucket(">=1000 us", atOrAbove1000us, totalCount),
        ];

    private static InterruptBucketDistributionViewModel CreateDistributionBucket(
        string label,
        long count,
        long totalCount
    )
    {
        var sharePercent = totalCount == 0 ? 0D : count / (double)totalCount * 100D;
        return new InterruptBucketDistributionViewModel(label, count, sharePercent);
    }

    [SkipLocalsInit]
    private static string CreateEventHeadline(string kind, string driver, SessionInterruptEvent sample)
    {
        Span<char> buffer = stackalloc char[128];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append(kind);
            builder.Append(" on CPU ");
            builder.Append((int)sample.CpuIndex);
            builder.Append(" by ");
            builder.Append(driver);
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    [SkipLocalsInit]
    private static string CreateEventDetails(SessionDriverInfo driverInfo, SessionInterruptEvent sample)
    {
        Span<char> buffer = stackalloc char[512];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append("Duration: ");
            builder.Append(sample.DurationMicroseconds, "N3");
            builder.AppendLine(" us");

            builder.Append("Routine: ");
            builder.AppendHex(sample.RoutineAddress, "0x".AsSpan());

            if (driverInfo.BaseAddress != 0 && sample.RoutineAddress >= driverInfo.BaseAddress)
            {
                builder.Append(" (+");
                builder.AppendHex(sample.RoutineAddress - driverInfo.BaseAddress, "0x".AsSpan());
                builder.Append(" from image base)");
            }

            builder.AppendLine();
            builder.Append("CPU: ");
            builder.AppendLine((int)sample.CpuIndex);
            builder.Append("QPC timestamp: ");
            builder.AppendLine(sample.TimestampQpc, "N0");
            builder.Append("Path: ");
            builder.AppendLine(FormatDetailValue(driverInfo.FullPath));
            builder.Append("Company: ");
            builder.AppendLine(FormatDetailValue(driverInfo.CompanyName));
            builder.Append("Version: ");
            builder.AppendLine(FormatDetailValue(driverInfo.ProductVersion));
            builder.Append("Description: ");
            builder.AppendLine(FormatDetailValue(driverInfo.Description));
            builder.Append("Image: ");
            builder.Append(FormatDetailValue(UiDriverFormatting.FormatImageRange(driverInfo)));
            builder.Append(", size ");
            builder.Append(FormatDetailValue(UiDriverFormatting.FormatImageSizeKb(driverInfo)));
            builder.Append(" KB");
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    private static string FormatDetailValue(string value) =>
        string.IsNullOrWhiteSpace(value) || value == "-" ? "unavailable" : value;
}

internal readonly record struct EventSelectionState(
    InterruptEventRowViewModel? SelectedEvent,
    bool HasSelectedEvent,
    string Headline,
    string Details
)
{
    public static EventSelectionState None { get; } = new(null, false, string.Empty, string.Empty);
}

internal readonly record struct RowSelectionState(
    string Headline,
    string Details,
    IReadOnlyList<InterruptBucketDistributionViewModel> Buckets
);
