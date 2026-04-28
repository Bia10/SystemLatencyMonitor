using System.Globalization;
using Bia.ValueBuffers;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class RecentInterruptEventFilterState : IDisposable
{
    private PooledReadOnlyList<InterruptEventRowViewModel>? _activeRows;

    public double MinimumDurationUs { get; private set; }

    public bool TryUpdateMinimumDuration(string value, out string? invalidSummary)
    {
        if (!TryParseMinimumDuration(value, out var minimumDurationUs))
        {
            invalidSummary =
                $"Enter a non-negative minimum duration in us. Keeping the current threshold at {MinimumDurationUs:N0} us.";
            return false;
        }

        MinimumDurationUs = minimumDurationUs;
        invalidSummary = null;
        return true;
    }

    public RecentInterruptEventFilterResult Apply(
        IReadOnlyList<InterruptEventRowViewModel>? sourceRows,
        RecentInterruptKindFilter kindFilter
    )
    {
        var previousRows = _activeRows;
        if (sourceRows is null || sourceRows.Count == 0)
        {
            _activeRows = null;
            previousRows?.Dispose();
            return new(Array.Empty<InterruptEventRowViewModel>(), BuildSummary(kindFilter, 0, 0, MinimumDurationUs));
        }

        var filteredRows = CreateFilteredRows(sourceRows, kindFilter, MinimumDurationUs);
        _activeRows = filteredRows;
        previousRows?.Dispose();
        return new(filteredRows, BuildSummary(kindFilter, filteredRows.Count, sourceRows.Count, MinimumDurationUs));
    }

    public void Dispose()
    {
        _activeRows?.Dispose();
        _activeRows = null;
    }

    internal static bool Matches(
        InterruptEventRowViewModel row,
        RecentInterruptKindFilter kindFilter,
        double minimumDurationUs
    )
    {
        if (minimumDurationUs > 0D && row.Sample.DurationMicroseconds < minimumDurationUs)
        {
            return false;
        }

        return kindFilter switch
        {
            RecentInterruptKindFilter.IsrOnly => row.Sample.Kind == SessionInterruptKind.Isr,
            RecentInterruptKindFilter.DpcOnly => row.Sample.Kind == SessionInterruptKind.Dpc,
            _ => true,
        };
    }

    private static PooledReadOnlyList<InterruptEventRowViewModel> CreateFilteredRows(
        IReadOnlyList<InterruptEventRowViewModel> sourceRows,
        RecentInterruptKindFilter kindFilter,
        double minimumDurationUs
    )
    {
        var matchCount = 0;
        for (var index = 0; index < sourceRows.Count; index++)
        {
            if (Matches(sourceRows[index], kindFilter, minimumDurationUs))
            {
                matchCount++;
            }
        }

        var filteredRows = new PooledReadOnlyList<InterruptEventRowViewModel>(matchCount);
        var outputIndex = 0;
        for (var index = 0; index < sourceRows.Count; index++)
        {
            var row = sourceRows[index];
            if (!Matches(row, kindFilter, minimumDurationUs))
            {
                continue;
            }

            filteredRows[outputIndex++] = row;
        }

        return filteredRows;
    }

    private static string BuildSummary(
        RecentInterruptKindFilter kindFilter,
        int visibleCount,
        int totalCount,
        double minimumDurationUs
    )
    {
        if (totalCount == 0)
        {
            return kindFilter switch
            {
                RecentInterruptKindFilter.IsrOnly => "Waiting for recent ISR events to populate the live grid.",
                RecentInterruptKindFilter.DpcOnly => "Waiting for recent DPC events to populate the live grid.",
                _ => "Waiting for recent interrupt events to populate the live grid.",
            };
        }

        var kindText = kindFilter switch
        {
            RecentInterruptKindFilter.IsrOnly => "ISR only",
            RecentInterruptKindFilter.DpcOnly => "DPC only",
            _ => "all events",
        };

        var scopeText = kindFilter switch
        {
            RecentInterruptKindFilter.IsrOnly => "recent ISR events",
            RecentInterruptKindFilter.DpcOnly => "recent DPC events",
            _ => "recent events",
        };

        var thresholdText = minimumDurationUs <= 0D ? "no minimum duration" : $">= {minimumDurationUs:N0} us";

        return $"Showing {visibleCount:N0} of {totalCount:N0} {scopeText}. Filter: {kindText}, {thresholdText}.";
    }

    private static bool TryParseMinimumDuration(string value, out double minimumDurationUs)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            minimumDurationUs = 0D;
            return true;
        }

        var styles = NumberStyles.AllowThousands | NumberStyles.Float;
        if (
            double.TryParse(value, styles, CultureInfo.CurrentCulture, out minimumDurationUs)
            || double.TryParse(value, styles, CultureInfo.InvariantCulture, out minimumDurationUs)
        )
        {
            if (minimumDurationUs < 0D)
            {
                minimumDurationUs = 0D;
                return false;
            }

            return true;
        }

        minimumDurationUs = 0D;
        return false;
    }
}

internal readonly record struct RecentInterruptEventFilterResult(
    IReadOnlyList<InterruptEventRowViewModel> Rows,
    string Summary
);
