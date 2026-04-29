using System.Runtime.CompilerServices;
using Bia.ValueBuffers;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class ProcessSelectionCoordinator
{
    private readonly PidSelectionCoordinator<ProcessRowViewModel> _selection = new(static row => row.Pid);

    public ProcessSelectionState Select(ProcessRowViewModel row, bool userInitiated) =>
        Build(_selection.Select(row, userInitiated));

    public ProcessSelectionState ReconcileRows(IReadOnlyList<ProcessRowViewModel> rows) =>
        Build(_selection.ReconcileRows(rows));

    private static ProcessSelectionState Build(PidSelectionResult<ProcessRowViewModel> selection)
    {
        if (!selection.HasSelection || selection.Row is null)
        {
            return ProcessSelectionState.None;
        }

        return new(
            selection.AssignSelection ? selection.Row : null,
            true,
            CreateProcessHeadline(selection.Row),
            CreateProcessDetails(selection.Row)
        );
    }

    [SkipLocalsInit]
    private static string CreateProcessHeadline(ProcessRowViewModel row)
    {
        if (row.Pid == "-")
        {
            return row.FileName;
        }

        Span<char> buffer = stackalloc char[128];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append(row.FileName);
            builder.Append(" (PID ");
            builder.Append(row.Pid);
            builder.Append(')');
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    [SkipLocalsInit]
    private static string CreateProcessDetails(ProcessRowViewModel row)
    {
        Span<char> buffer = stackalloc char[512];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append("Session faults: ");
            builder.AppendLine(row.SessionHardFaultCountText);
            builder.Append("Recent rate: ");
            builder.Append(row.RecentFaultsPerSecondText);
            builder.AppendLine(" faults/s");
            builder.Append("Stall: ");
            builder.Append(row.SessionTotalStallMsText);
            builder.Append(" ms session, ");
            builder.Append(row.AverageStallMsText);
            builder.Append(" ms average, ");
            builder.Append(row.PeakStallMsText);
            builder.AppendLine(" ms peak");
            builder.Append("Overhead: ");
            builder.Append(row.CurrentOverheadPercentText);
            builder.Append("% latest active window, ");
            builder.Append(row.SessionOverheadPercentText);
            builder.AppendLine("% session");
            builder.Append("Read total: ");
            builder.Append(row.SessionReadMbText);
            builder.AppendLine(" MB");
            if (!string.IsNullOrWhiteSpace(row.LatestFileNameText))
            {
                builder.Append("Latest file: ");
                builder.AppendLine(row.LatestFileNameText);
            }

            builder.Append("Memory: ");
            builder.Append(row.WorkingSetMbText);
            builder.Append(" MB working set, ");
            builder.Append(row.PrivateMbText);
            builder.Append(" MB private, ");
            builder.Append(row.PagefileMbText);
            builder.Append(" MB pagefile");
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }
}

internal readonly record struct ProcessSelectionState(
    ProcessRowViewModel? SelectedProcess,
    bool HasSelectedProcess,
    string Headline,
    string Details
)
{
    public static ProcessSelectionState None { get; } = new(null, false, string.Empty, string.Empty);
}

internal sealed class SoftFaultSelectionCoordinator
{
    private readonly PidSelectionCoordinator<SoftFaultProcessRowViewModel> _selection = new(static row => row.Pid);

    public SoftFaultProcessSelectionState Select(SoftFaultProcessRowViewModel row, bool userInitiated) =>
        Build(_selection.Select(row, userInitiated));

    public SoftFaultProcessSelectionState ReconcileRows(IReadOnlyList<SoftFaultProcessRowViewModel> rows) =>
        Build(_selection.ReconcileRows(rows));

    private static SoftFaultProcessSelectionState Build(PidSelectionResult<SoftFaultProcessRowViewModel> selection)
    {
        if (!selection.HasSelection || selection.Row is null)
        {
            return SoftFaultProcessSelectionState.None;
        }

        return new(
            selection.AssignSelection ? selection.Row : null,
            true,
            CreateProcessHeadline(selection.Row),
            CreateProcessDetails(selection.Row)
        );
    }

    [SkipLocalsInit]
    private static string CreateProcessHeadline(SoftFaultProcessRowViewModel row)
    {
        if (row.Pid == "-")
        {
            return row.FileName;
        }

        Span<char> buffer = stackalloc char[128];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append(row.FileName);
            builder.Append(" (PID ");
            builder.Append(row.Pid);
            builder.Append(')');
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    [SkipLocalsInit]
    private static string CreateProcessDetails(SoftFaultProcessRowViewModel row)
    {
        Span<char> buffer = stackalloc char[512];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.Append("Session faults: ");
            builder.AppendLine(row.SoftFaultCountText);
            builder.Append("Recent rate: ");
            builder.Append(row.RecentFaultsPerSecondText);
            builder.AppendLine(" faults/s");
            builder.Append("Breakdown: ");
            builder.Append(row.TransitionFaultCountText);
            builder.Append(" transition, ");
            builder.Append(row.DemandZeroFaultCountText);
            builder.Append(" demand-zero, ");
            builder.Append(row.CopyOnWriteFaultCountText);
            builder.Append(" copy-on-write, ");
            builder.Append(row.GuardPageFaultCountText);
            builder.AppendLine(" guard-page");
            builder.Append("Memory: ");
            builder.Append(row.WorkingSetMbText);
            builder.Append(" MB working set, ");
            builder.Append(row.PrivateMbText);
            builder.Append(" MB private, ");
            builder.Append(row.PagefileMbText);
            builder.Append(" MB pagefile");
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }
}

internal readonly record struct SoftFaultProcessSelectionState(
    SoftFaultProcessRowViewModel? SelectedProcess,
    bool HasSelectedProcess,
    string Headline,
    string Details
)
{
    public static SoftFaultProcessSelectionState None { get; } = new(null, false, string.Empty, string.Empty);
}
