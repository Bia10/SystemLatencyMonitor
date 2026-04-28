using Bia.ValueBuffers;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

internal readonly record struct DriverMetadataDisplay(
    string Name,
    string Description,
    string Company,
    string Version,
    string ImageRange,
    string ImageSizeKb,
    string Path
);

internal readonly record struct RecentInterruptEvent(long SequenceId, int SlotIndex, SessionInterruptEvent Sample);

internal readonly record struct DriverGridSnapshot(
    PooledReadOnlyList<InterruptRowSnapshot>? DpcRows,
    PooledReadOnlyList<InterruptRowSnapshot>? IsrRows,
    PooledReadOnlyList<RecentInterruptEventSnapshot> AllRecentEvents,
    PooledReadOnlyList<RecentInterruptEventSnapshot> IsrRecentEvents,
    PooledReadOnlyList<RecentInterruptEventSnapshot> DpcRecentEvents
);

internal readonly record struct RecentInterruptEventSnapshot(
    int SlotIndex,
    long SequenceId,
    string Kind,
    string Driver,
    string Cpu,
    string DurationUs,
    string RoutineAddress,
    string TimestampQpc,
    SessionInterruptEvent Sample,
    SessionDriverInfo DriverInfo
);

internal readonly record struct PinnedInterruptEvent(
    long SequenceId,
    string Kind,
    string Driver,
    SessionInterruptEvent Sample,
    SessionDriverInfo DriverInfo
)
{
    public bool HasValue => SequenceId >= 0;
}

public readonly record struct InterruptRowSnapshot(
    string DriverIdentity,
    string Driver,
    string DriverDescription,
    string Company,
    string Version,
    string ImageRange,
    string ImageSizeKb,
    string Path,
    string PeakUs,
    string AverageUs,
    string TotalMs,
    string TotalPercent,
    long Count,
    string CountBelow250us,
    string Count250to500us,
    string Count500to999us,
    string Count1000usPlus,
    long CountBelow250usValue,
    long Count250to500usValue,
    long Count500to999usValue,
    long Count1000usPlusValue
);
