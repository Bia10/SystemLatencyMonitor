using Bia.ValueBuffers;
using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Driver-attributed DPC and ISR tables plus a rolling recent-events panel. Subscribes to the
/// per-event interrupt stream and coalesces all activity into a single render-frame snapshot
/// (~16 ms) so per-event ETW callbacks never reach the dispatcher directly. State accumulation,
/// row sorting, and snapshot formatting all run on the chunk-emission thread; only the bound
/// property assignment runs on the UI thread.
/// </summary>
public sealed partial class DriverTableViewModel : ViewModelBase, IDisposable
{
    private const int RecentEventFilterAllIndex = 0;
    private const int RecentEventFilterIsrIndex = 1;
    private const int RecentEventFilterDpcIndex = 2;

    private readonly SystemLatencyMonitor.Contracts.ILatencySessionService _session;
    private readonly RefreshRateSubscriptionCoordinator _refreshSubscriptionCoordinator;
    private readonly InterruptStateProjector _projector;
    private readonly DriverSelectionCoordinator _selectionCoordinator;
    private readonly InterruptDriverRowBinder<DpcRowViewModel> _dpcRowBinder;
    private readonly InterruptDriverRowBinder<IsrRowViewModel> _isrRowBinder;
    private readonly RecentInterruptEventRowStore _recentEventRows = new();
    private readonly RecentInterruptEventFilterState _recentEventFilter = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDpcRows))]
    [NotifyPropertyChangedFor(nameof(ShowDpcEmptyState))]
    private IReadOnlyList<DpcRowViewModel> _dpcRows = Array.Empty<DpcRowViewModel>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIsrRows))]
    [NotifyPropertyChangedFor(nameof(ShowIsrEmptyState))]
    private IReadOnlyList<IsrRowViewModel> _isrRows = Array.Empty<IsrRowViewModel>();

    [ObservableProperty]
    private IReadOnlyList<InterruptEventRowViewModel> _recentEvents = Array.Empty<InterruptEventRowViewModel>();

    [ObservableProperty]
    private int _recentEventKindFilterIndex = RecentEventFilterAllIndex;

    [ObservableProperty]
    private string _recentEventMinimumDurationUsText = "0";

    [ObservableProperty]
    private string _recentEventFilterSummary =
        $"Showing up to {InterruptStateProjector.RecentEventCapacity:N0} recent events from the selected live stream window.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDpcRow))]
    private DpcRowViewModel? _selectedDpcRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedIsrRow))]
    private IsrRowViewModel? _selectedIsrRow;

    [ObservableProperty]
    private InterruptEventRowViewModel? _selectedEvent;

    [ObservableProperty]
    private bool _hasSelectedEvent;

    [ObservableProperty]
    private string _selectedEventHeadline = "No event selected";

    [ObservableProperty]
    private string _selectedEventDetails =
        "Click a recent event to inspect the firing driver, routine address, CPU, and precise duration.";

    [ObservableProperty]
    private string _selectedDpcHeadline = "DPC population analysis will appear after the first driver row.";

    [ObservableProperty]
    private string _selectedDpcDetails =
        "Select a DPC driver row to inspect its interrupt-time population and session counts.";

    [ObservableProperty]
    private IReadOnlyList<InterruptBucketDistributionViewModel> _selectedDpcBuckets =
        Array.Empty<InterruptBucketDistributionViewModel>();

    [ObservableProperty]
    private string _selectedIsrHeadline = "ISR population analysis will appear after the first driver row.";

    [ObservableProperty]
    private string _selectedIsrDetails =
        "Select an ISR driver row to inspect its interrupt-time population and session counts.";

    [ObservableProperty]
    private IReadOnlyList<InterruptBucketDistributionViewModel> _selectedIsrBuckets =
        Array.Empty<InterruptBucketDistributionViewModel>();

    public DriverTableViewModel(
        SystemLatencyMonitor.Contracts.ILatencySessionService session,
        UiRefreshSettings refreshSettings,
        InterruptStateProjector projector,
        DriverSelectionCoordinator selectionCoordinator
    )
    {
        _session = session;
        _projector = projector;
        _selectionCoordinator = selectionCoordinator;
        _dpcRowBinder = new(static () => new DpcRowViewModel(), static (row, snapshot) => row.Apply(snapshot));
        _isrRowBinder = new(static () => new IsrRowViewModel(), static (row, snapshot) => row.Apply(snapshot));

        _refreshSubscriptionCoordinator = new RefreshRateSubscriptionCoordinator(
            refreshSettings,
            BindInterruptSubscription
        );
    }

    private IDisposable BindInterruptSubscription(TimeSpan frameInterval) =>
        _session
            .InterruptEvents.Chunk(frameInterval)
            .Where(static chunk => chunk.Length > 0)
            .Select(_projector, static (chunk, projector) => projector.AccumulateAndBuildSnapshot(chunk))
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (snapshot, vm) => vm.ApplySnapshot(snapshot));

    public bool HasDpcRows => DpcRows.Count > 0;

    public bool HasIsrRows => IsrRows.Count > 0;

    public bool HasSelectedDpcRow => SelectedDpcRow is not null;

    public bool HasSelectedIsrRow => SelectedIsrRow is not null;

    public bool ShowDpcEmptyState => !HasDpcRows;

    public bool ShowIsrEmptyState => !HasIsrRows;

    partial void OnRecentEventKindFilterIndexChanged(int value)
    {
        ApplyRecentEventFilter();
    }

    partial void OnRecentEventMinimumDurationUsTextChanged(string value)
    {
        if (!_recentEventFilter.TryUpdateMinimumDuration(value, out var invalidSummary))
        {
            RecentEventFilterSummary = invalidSummary!;
            return;
        }

        ApplyRecentEventFilter();
    }

    partial void OnSelectedDpcRowChanged(DpcRowViewModel? value) =>
        ApplyDpcSelection(_selectionCoordinator.CreateDpcSelection(value));

    partial void OnSelectedIsrRowChanged(IsrRowViewModel? value) =>
        ApplyIsrSelection(_selectionCoordinator.CreateIsrSelection(value));

    partial void OnSelectedEventChanged(InterruptEventRowViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        ApplyEventSelection(_selectionCoordinator.RecordSelectedEvent(value));
    }

    private void ApplySnapshot(DriverGridSnapshot snapshot)
    {
        if (snapshot.DpcRows is not null)
        {
            ApplyDpcRows(snapshot.DpcRows);
        }

        if (snapshot.IsrRows is not null)
        {
            ApplyIsrRows(snapshot.IsrRows);
        }

        _recentEventRows.UpdateSources(snapshot.AllRecentEvents, snapshot.IsrRecentEvents, snapshot.DpcRecentEvents);
        snapshot.AllRecentEvents.Dispose();
        snapshot.IsrRecentEvents.Dispose();
        snapshot.DpcRecentEvents.Dispose();

        ApplyRecentEventFilter();
    }

    private void ApplyDpcRows(PooledReadOnlyList<InterruptRowSnapshot> snapshots)
    {
        var rows = _dpcRowBinder.Materialize(snapshots, out var requiresRebind);
        snapshots.Dispose();
        if (requiresRebind)
        {
            DpcRows = rows;
        }

        if (rows.Length > 0)
        {
            SelectedDpcRow ??= rows[0];
            ApplyDpcSelection(_selectionCoordinator.CreateDpcSelection(SelectedDpcRow));
        }
    }

    private void ApplyIsrRows(PooledReadOnlyList<InterruptRowSnapshot> snapshots)
    {
        var rows = _isrRowBinder.Materialize(snapshots, out var requiresRebind);
        snapshots.Dispose();
        if (requiresRebind)
        {
            IsrRows = rows;
        }

        if (rows.Length > 0)
        {
            SelectedIsrRow ??= rows[0];
            ApplyIsrSelection(_selectionCoordinator.CreateIsrSelection(SelectedIsrRow));
        }
    }

    private void ApplyRecentEventFilter()
    {
        var recentEventKindFilter = GetRecentEventKindFilter();
        var filterResult = _recentEventFilter.Apply(
            _recentEventRows.GetSourceRows(recentEventKindFilter),
            recentEventKindFilter
        );
        RecentEvents = filterResult.Rows;
        RecentEventFilterSummary = filterResult.Summary;
        ApplyRecentEventSelection(filterResult.Rows);
    }

    private void ApplyRecentEventSelection(IReadOnlyList<InterruptEventRowViewModel> recentRows)
    {
        var eventSelection = _selectionCoordinator.ReconcileRecentEvents(recentRows);
        if (!eventSelection.HasSelectedEvent)
        {
            return;
        }

        if (eventSelection.SelectedEvent is not null)
        {
            if (!ReferenceEquals(SelectedEvent, eventSelection.SelectedEvent))
            {
                SelectedEvent = eventSelection.SelectedEvent;
            }
        }
        else if (SelectedEvent is not null)
        {
            SelectedEvent = null;
        }

        ApplyEventSelection(eventSelection);
    }

    private RecentInterruptKindFilter GetRecentEventKindFilter() =>
        RecentEventKindFilterIndex switch
        {
            RecentEventFilterIsrIndex => RecentInterruptKindFilter.IsrOnly,
            RecentEventFilterDpcIndex => RecentInterruptKindFilter.DpcOnly,
            _ => RecentInterruptKindFilter.All,
        };

    internal static bool MatchesRecentEventFilter(
        InterruptEventRowViewModel row,
        RecentInterruptKindFilter kindFilter,
        double minimumDurationUs
    ) => RecentInterruptEventFilterState.Matches(row, kindFilter, minimumDurationUs);

    private void ApplyEventSelection(EventSelectionState selection)
    {
        if (!selection.HasSelectedEvent)
        {
            return;
        }

        HasSelectedEvent = true;
        SelectedEventHeadline = selection.Headline;
        SelectedEventDetails = selection.Details;
    }

    private void ApplyDpcSelection(RowSelectionState selection)
    {
        SelectedDpcHeadline = selection.Headline;
        SelectedDpcDetails = selection.Details;
        SelectedDpcBuckets = selection.Buckets;
    }

    private void ApplyIsrSelection(RowSelectionState selection)
    {
        SelectedIsrHeadline = selection.Headline;
        SelectedIsrDetails = selection.Details;
        SelectedIsrBuckets = selection.Buckets;
    }

    public void Dispose()
    {
        _refreshSubscriptionCoordinator.Dispose();
        _projector.Dispose();
        _dpcRowBinder.Dispose();
        _isrRowBinder.Dispose();
        _recentEventRows.Dispose();
        _recentEventFilter.Dispose();
    }
}
