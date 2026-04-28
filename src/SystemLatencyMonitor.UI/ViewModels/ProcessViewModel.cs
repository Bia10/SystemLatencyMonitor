using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Shell view-model for the Processes page. Each diagnostics surface owns its own tab-level state
/// so future process diagnostics such as handles/leaks can be added as another tab without
/// reshaping the page contract again.
/// </summary>
public sealed partial class ProcessViewModel : ViewModelBase, IDisposable
{
    [ObservableProperty]
    private int _selectedTabIndex;

    public ProcessViewModel(SystemLatencyMonitor.Contracts.ILatencySessionService session)
    {
        HardFaults = new HardFaultProcessTabViewModel(session);
        SoftFaults = new SoftFaultProcessTabViewModel(session);
    }

    public HardFaultProcessTabViewModel HardFaults { get; }

    public SoftFaultProcessTabViewModel SoftFaults { get; }

    public void Dispose()
    {
        HardFaults.Dispose();
        SoftFaults.Dispose();
    }
}

public sealed partial class HardFaultProcessTabViewModel : ViewModelBase, IDisposable
{
    private const string DefaultHeadline = "No process selected";
    private const string DefaultDetails =
        "Select a process row to pin hard-fault, stall, file, read, and memory details.";

    private readonly Dictionary<int, ProcessRowViewModel> _rowsByPid = new();
    private readonly IDisposable _subscription;
    private readonly ProcessHardFaultProjector _projector = new();
    private readonly ProcessSelectionCoordinator _selectionCoordinator = new();
    private ProcessRowViewModel[] _orderedRows = Array.Empty<ProcessRowViewModel>();
    private bool _applyingSelection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
    private IReadOnlyList<ProcessRowViewModel> _processRows = Array.Empty<ProcessRowViewModel>();

    [ObservableProperty]
    private string _emptyStateText = "Waiting for hard-fault activity.";

    [ObservableProperty]
    private ProcessRowViewModel? _selectedProcess;

    [ObservableProperty]
    private bool _hasSelectedProcess;

    [ObservableProperty]
    private string _selectedProcessHeadline = DefaultHeadline;

    [ObservableProperty]
    private string _selectedProcessDetails = DefaultDetails;

    public HardFaultProcessTabViewModel(SystemLatencyMonitor.Contracts.ILatencySessionService session)
    {
        _subscription = session
            .HardFaults.Select(_projector, static (samples, projector) => projector.AccumulateAndBuildSnapshot(samples))
            .Where(static snapshot => snapshot.HasChanges)
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (snapshot, vm) => vm.ApplySnapshot(snapshot));
    }

    public bool HasRows => ProcessRows.Count > 0;

    public bool ShowEmptyState => !HasRows;

    private void ApplySnapshot(ProcessRowsSnapshot snapshot)
    {
        if (snapshot.Rows is null)
        {
            return;
        }

        var rows = MaterializeRows(snapshot.Rows);
        snapshot.Rows.Dispose();
        EmptyStateText = snapshot.EmptyStateText;
        ApplySelection(_selectionCoordinator.ReconcileRows(rows));
    }

    partial void OnSelectedProcessChanged(ProcessRowViewModel? value)
    {
        if (value is null || _applyingSelection)
        {
            return;
        }

        ApplySelection(_selectionCoordinator.Select(value, userInitiated: true));
    }

    private ProcessRowViewModel[] MaterializeRows(PooledReadOnlyList<ProcessRowSnapshot> snapshots)
    {
        var requiresRebind = HasRowOrderChanged(snapshots);
        var rows = requiresRebind ? new ProcessRowViewModel[snapshots.Count] : _orderedRows;
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            var row = GetOrCreateRow(snapshot.PidValue);

            row.Apply(snapshot);
            rows[index] = row;
        }

        if (requiresRebind)
        {
            _orderedRows = rows;
            ProcessRows = rows;
        }

        return rows;
    }

    private bool HasRowOrderChanged(PooledReadOnlyList<ProcessRowSnapshot> snapshots)
    {
        if (_orderedRows.Length != snapshots.Count)
        {
            return true;
        }

        for (var index = 0; index < snapshots.Count; index++)
        {
            if (_orderedRows[index].PidValue != snapshots[index].PidValue)
            {
                return true;
            }
        }

        return false;
    }

    private ProcessRowViewModel GetOrCreateRow(int pidValue)
    {
        if (_rowsByPid.TryGetValue(pidValue, out var row))
        {
            return row;
        }

        row = new ProcessRowViewModel();
        _rowsByPid.Add(pidValue, row);
        return row;
    }

    private void ApplySelection(ProcessSelectionState selection)
    {
        if (!selection.HasSelectedProcess)
        {
            ClearSelection();
            return;
        }

        if (selection.SelectedProcess is not null && !ReferenceEquals(SelectedProcess, selection.SelectedProcess))
        {
            _applyingSelection = true;
            try
            {
                SelectedProcess = selection.SelectedProcess;
            }
            finally
            {
                _applyingSelection = false;
            }
        }

        HasSelectedProcess = true;
        SelectedProcessHeadline = selection.Headline;
        SelectedProcessDetails = selection.Details;
    }

    private void ClearSelection()
    {
        _applyingSelection = true;
        try
        {
            SelectedProcess = null;
        }
        finally
        {
            _applyingSelection = false;
        }

        HasSelectedProcess = false;
        SelectedProcessHeadline = DefaultHeadline;
        SelectedProcessDetails = DefaultDetails;
    }

    public void Dispose()
    {
        _subscription.Dispose();
        _projector.Dispose();
        _orderedRows = Array.Empty<ProcessRowViewModel>();
    }
}

public sealed partial class SoftFaultProcessTabViewModel : ViewModelBase, IDisposable
{
    private const string DefaultHeadline = "No process selected";
    private const string DefaultDetails =
        "Select a process row to pin soft-fault counts, fault-type breakdown, and memory details.";

    private readonly Dictionary<int, SoftFaultProcessRowViewModel> _rowsByPid = new();
    private readonly IDisposable _subscription;
    private readonly ProcessSoftFaultProjector _projector = new();
    private readonly SoftFaultSelectionCoordinator _selectionCoordinator = new();
    private SoftFaultProcessRowViewModel[] _orderedRows = Array.Empty<SoftFaultProcessRowViewModel>();
    private bool _applyingSelection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
    private IReadOnlyList<SoftFaultProcessRowViewModel> _processRows = Array.Empty<SoftFaultProcessRowViewModel>();

    [ObservableProperty]
    private string _emptyStateText = "Waiting for soft page-fault activity.";

    [ObservableProperty]
    private SoftFaultProcessRowViewModel? _selectedProcess;

    [ObservableProperty]
    private bool _hasSelectedProcess;

    [ObservableProperty]
    private string _selectedProcessHeadline = DefaultHeadline;

    [ObservableProperty]
    private string _selectedProcessDetails = DefaultDetails;

    public SoftFaultProcessTabViewModel(SystemLatencyMonitor.Contracts.ILatencySessionService session)
    {
        _subscription = session
            .SoftFaults.Select(_projector, static (samples, projector) => projector.AccumulateAndBuildSnapshot(samples))
            .Where(static snapshot => snapshot.HasChanges)
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (snapshot, vm) => vm.ApplySnapshot(snapshot));
    }

    public bool HasRows => ProcessRows.Count > 0;

    public bool ShowEmptyState => !HasRows;

    private void ApplySnapshot(SoftFaultProcessRowsSnapshot snapshot)
    {
        if (snapshot.Rows is null)
        {
            return;
        }

        var rows = MaterializeRows(snapshot.Rows);
        snapshot.Rows.Dispose();
        EmptyStateText = snapshot.EmptyStateText;
        ApplySelection(_selectionCoordinator.ReconcileRows(rows));
    }

    partial void OnSelectedProcessChanged(SoftFaultProcessRowViewModel? value)
    {
        if (value is null || _applyingSelection)
        {
            return;
        }

        ApplySelection(_selectionCoordinator.Select(value, userInitiated: true));
    }

    private SoftFaultProcessRowViewModel[] MaterializeRows(PooledReadOnlyList<SoftFaultProcessRowSnapshot> snapshots)
    {
        var requiresRebind = HasRowOrderChanged(snapshots);
        var rows = requiresRebind ? new SoftFaultProcessRowViewModel[snapshots.Count] : _orderedRows;
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            var row = GetOrCreateRow(snapshot.PidValue);

            row.Apply(snapshot);
            rows[index] = row;
        }

        if (requiresRebind)
        {
            _orderedRows = rows;
            ProcessRows = rows;
        }

        return rows;
    }

    private bool HasRowOrderChanged(PooledReadOnlyList<SoftFaultProcessRowSnapshot> snapshots)
    {
        if (_orderedRows.Length != snapshots.Count)
        {
            return true;
        }

        for (var index = 0; index < snapshots.Count; index++)
        {
            if (_orderedRows[index].PidValue != snapshots[index].PidValue)
            {
                return true;
            }
        }

        return false;
    }

    private SoftFaultProcessRowViewModel GetOrCreateRow(int pidValue)
    {
        if (_rowsByPid.TryGetValue(pidValue, out var row))
        {
            return row;
        }

        row = new SoftFaultProcessRowViewModel();
        _rowsByPid.Add(pidValue, row);
        return row;
    }

    private void ApplySelection(SoftFaultProcessSelectionState selection)
    {
        if (!selection.HasSelectedProcess)
        {
            ClearSelection();
            return;
        }

        if (selection.SelectedProcess is not null && !ReferenceEquals(SelectedProcess, selection.SelectedProcess))
        {
            _applyingSelection = true;
            try
            {
                SelectedProcess = selection.SelectedProcess;
            }
            finally
            {
                _applyingSelection = false;
            }
        }

        HasSelectedProcess = true;
        SelectedProcessHeadline = selection.Headline;
        SelectedProcessDetails = selection.Details;
    }

    private void ClearSelection()
    {
        _applyingSelection = true;
        try
        {
            SelectedProcess = null;
        }
        finally
        {
            _applyingSelection = false;
        }

        HasSelectedProcess = false;
        SelectedProcessHeadline = DefaultHeadline;
        SelectedProcessDetails = DefaultDetails;
    }

    public void Dispose()
    {
        _subscription.Dispose();
        _projector.Dispose();
        _orderedRows = Array.Empty<SoftFaultProcessRowViewModel>();
    }
}

public sealed class ProcessRowViewModel : ViewModelBase
{
    public int PidValue { get; private set; }

    private string _fileName = string.Empty;
    private string _pid = string.Empty;
    private string _sessionHardFaultCountText = string.Empty;
    private string _recentFaultsPerSecondText = string.Empty;
    private string _sessionTotalStallMsText = string.Empty;
    private string _averageStallMsText = string.Empty;
    private string _peakStallMsText = string.Empty;
    private string _sessionReadMbText = string.Empty;
    private string _currentStallSharePercentText = string.Empty;
    private string _currentOverheadPercentText = string.Empty;
    private string _sessionOverheadPercentText = string.Empty;
    private string _workingSetMbText = string.Empty;
    private string _privateMbText = string.Empty;
    private string _pagefileMbText = string.Empty;
    private string _latestFileNameText = string.Empty;

    public string FileName
    {
        get => _fileName;
        private set => SetProperty(ref _fileName, value);
    }

    public string Pid
    {
        get => _pid;
        private set => SetProperty(ref _pid, value);
    }

    public string SessionHardFaultCountText
    {
        get => _sessionHardFaultCountText;
        private set => SetProperty(ref _sessionHardFaultCountText, value);
    }

    public string RecentFaultsPerSecondText
    {
        get => _recentFaultsPerSecondText;
        private set => SetProperty(ref _recentFaultsPerSecondText, value);
    }

    public string SessionTotalStallMsText
    {
        get => _sessionTotalStallMsText;
        private set => SetProperty(ref _sessionTotalStallMsText, value);
    }

    public string AverageStallMsText
    {
        get => _averageStallMsText;
        private set => SetProperty(ref _averageStallMsText, value);
    }

    public string PeakStallMsText
    {
        get => _peakStallMsText;
        private set => SetProperty(ref _peakStallMsText, value);
    }

    public string SessionReadMbText
    {
        get => _sessionReadMbText;
        private set => SetProperty(ref _sessionReadMbText, value);
    }

    public string CurrentStallSharePercentText
    {
        get => _currentStallSharePercentText;
        private set => SetProperty(ref _currentStallSharePercentText, value);
    }

    public string CurrentOverheadPercentText
    {
        get => _currentOverheadPercentText;
        private set => SetProperty(ref _currentOverheadPercentText, value);
    }

    public string SessionOverheadPercentText
    {
        get => _sessionOverheadPercentText;
        private set => SetProperty(ref _sessionOverheadPercentText, value);
    }

    public string WorkingSetMbText
    {
        get => _workingSetMbText;
        private set => SetProperty(ref _workingSetMbText, value);
    }

    public string PrivateMbText
    {
        get => _privateMbText;
        private set => SetProperty(ref _privateMbText, value);
    }

    public string PagefileMbText
    {
        get => _pagefileMbText;
        private set => SetProperty(ref _pagefileMbText, value);
    }

    public string LatestFileNameText
    {
        get => _latestFileNameText;
        private set => SetProperty(ref _latestFileNameText, value);
    }

    internal void Apply(ProcessRowSnapshot snapshot)
    {
        PidValue = snapshot.PidValue;
        FileName = snapshot.FileName;
        Pid = snapshot.Pid;
        SessionHardFaultCountText = snapshot.SessionHardFaultCountText;
        RecentFaultsPerSecondText = snapshot.RecentFaultsPerSecondText;
        SessionTotalStallMsText = snapshot.SessionTotalStallMsText;
        AverageStallMsText = snapshot.AverageStallMsText;
        PeakStallMsText = snapshot.PeakStallMsText;
        SessionReadMbText = snapshot.SessionReadMbText;
        CurrentStallSharePercentText = snapshot.CurrentStallSharePercentText;
        CurrentOverheadPercentText = snapshot.CurrentOverheadPercentText;
        SessionOverheadPercentText = snapshot.SessionOverheadPercentText;
        WorkingSetMbText = snapshot.WorkingSetMbText;
        PrivateMbText = snapshot.PrivateMbText;
        PagefileMbText = snapshot.PagefileMbText;
        LatestFileNameText = snapshot.LatestFileNameText;
    }
}

public sealed class SoftFaultProcessRowViewModel : ViewModelBase
{
    public int PidValue { get; private set; }

    private string _fileName = string.Empty;
    private string _pid = string.Empty;
    private string _softFaultCountText = string.Empty;
    private string _recentFaultsPerSecondText = string.Empty;
    private string _transitionFaultCountText = string.Empty;
    private string _demandZeroFaultCountText = string.Empty;
    private string _copyOnWriteFaultCountText = string.Empty;
    private string _guardPageFaultCountText = string.Empty;
    private string _workingSetMbText = string.Empty;
    private string _privateMbText = string.Empty;
    private string _pagefileMbText = string.Empty;

    public string FileName
    {
        get => _fileName;
        private set => SetProperty(ref _fileName, value);
    }

    public string Pid
    {
        get => _pid;
        private set => SetProperty(ref _pid, value);
    }

    public string SoftFaultCountText
    {
        get => _softFaultCountText;
        private set => SetProperty(ref _softFaultCountText, value);
    }

    public string RecentFaultsPerSecondText
    {
        get => _recentFaultsPerSecondText;
        private set => SetProperty(ref _recentFaultsPerSecondText, value);
    }

    public string TransitionFaultCountText
    {
        get => _transitionFaultCountText;
        private set => SetProperty(ref _transitionFaultCountText, value);
    }

    public string DemandZeroFaultCountText
    {
        get => _demandZeroFaultCountText;
        private set => SetProperty(ref _demandZeroFaultCountText, value);
    }

    public string CopyOnWriteFaultCountText
    {
        get => _copyOnWriteFaultCountText;
        private set => SetProperty(ref _copyOnWriteFaultCountText, value);
    }

    public string GuardPageFaultCountText
    {
        get => _guardPageFaultCountText;
        private set => SetProperty(ref _guardPageFaultCountText, value);
    }

    public string WorkingSetMbText
    {
        get => _workingSetMbText;
        private set => SetProperty(ref _workingSetMbText, value);
    }

    public string PrivateMbText
    {
        get => _privateMbText;
        private set => SetProperty(ref _privateMbText, value);
    }

    public string PagefileMbText
    {
        get => _pagefileMbText;
        private set => SetProperty(ref _pagefileMbText, value);
    }

    internal void Apply(SoftFaultProcessRowSnapshot snapshot)
    {
        PidValue = snapshot.PidValue;
        FileName = snapshot.FileName;
        Pid = snapshot.Pid;
        SoftFaultCountText = snapshot.SoftFaultCountText;
        RecentFaultsPerSecondText = snapshot.RecentFaultsPerSecondText;
        TransitionFaultCountText = snapshot.TransitionFaultCountText;
        DemandZeroFaultCountText = snapshot.DemandZeroFaultCountText;
        CopyOnWriteFaultCountText = snapshot.CopyOnWriteFaultCountText;
        GuardPageFaultCountText = snapshot.GuardPageFaultCountText;
        WorkingSetMbText = snapshot.WorkingSetMbText;
        PrivateMbText = snapshot.PrivateMbText;
        PagefileMbText = snapshot.PagefileMbText;
    }
}

internal readonly record struct ProcessRowSnapshot(
    int PidValue,
    string FileName,
    string Pid,
    string SessionHardFaultCountText,
    string RecentFaultsPerSecondText,
    string SessionTotalStallMsText,
    string AverageStallMsText,
    string PeakStallMsText,
    string SessionReadMbText,
    string CurrentStallSharePercentText,
    string CurrentOverheadPercentText,
    string SessionOverheadPercentText,
    string WorkingSetMbText,
    string PrivateMbText,
    string PagefileMbText,
    string LatestFileNameText
);

internal readonly record struct ProcessRowsSnapshot(
    PooledReadOnlyList<ProcessRowSnapshot>? Rows,
    string EmptyStateText,
    bool HasChanges
)
{
    public static ProcessRowsSnapshot NoChange { get; } = new(null, string.Empty, false);
}

internal readonly record struct SoftFaultProcessRowSnapshot(
    int PidValue,
    string FileName,
    string Pid,
    string SoftFaultCountText,
    string RecentFaultsPerSecondText,
    string TransitionFaultCountText,
    string DemandZeroFaultCountText,
    string CopyOnWriteFaultCountText,
    string GuardPageFaultCountText,
    string WorkingSetMbText,
    string PrivateMbText,
    string PagefileMbText
);

internal readonly record struct SoftFaultProcessRowsSnapshot(
    PooledReadOnlyList<SoftFaultProcessRowSnapshot>? Rows,
    string EmptyStateText,
    bool HasChanges
)
{
    public static SoftFaultProcessRowsSnapshot NoChange { get; } = new(null, string.Empty, false);
}
