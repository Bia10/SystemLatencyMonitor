namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class PidSelectionCoordinator<TRow>(Func<TRow, string> getPid)
    where TRow : class
{
    private readonly Func<TRow, string> _getPid = getPid;
    private bool _hasUserSelectedRow;
    private string _selectedPid = string.Empty;

    public PidSelectionResult<TRow> Select(TRow row, bool userInitiated)
    {
        if (userInitiated)
        {
            _hasUserSelectedRow = true;
        }

        _selectedPid = _getPid(row);
        return new(row, HasSelection: true, AssignSelection: false);
    }

    public PidSelectionResult<TRow> ReconcileRows(IReadOnlyList<TRow> rows)
    {
        if (!_hasUserSelectedRow)
        {
            return rows.Count == 0
                ? PidSelectionResult<TRow>.None
                : new(rows[0], HasSelection: true, AssignSelection: true);
        }

        if (string.IsNullOrEmpty(_selectedPid))
        {
            return PidSelectionResult<TRow>.None;
        }

        for (var index = 0; index < rows.Count; index++)
        {
            if (_getPid(rows[index]) == _selectedPid)
            {
                return new(rows[index], HasSelection: true, AssignSelection: true);
            }
        }

        return PidSelectionResult<TRow>.None;
    }
}

internal readonly record struct PidSelectionResult<TRow>(TRow? Row, bool HasSelection, bool AssignSelection)
    where TRow : class
{
    public static PidSelectionResult<TRow> None { get; } = new(null, false, false);
}
