using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Per-CPU interrupt counters with a per-driver drill-in. Subscribes to the raw per-event
/// interrupt stream and coalesces updates into a single render frame (~8 ms) so the UI thread
/// is never flooded by thousands of per-event dispatcher posts. Accumulation runs on the
/// chunk-emission thread; UI mutation runs on the Avalonia dispatcher.
///
/// Selecting a CPU row reveals which drivers ran on that core, with their cumulative interrupt
/// time, peak duration, and ISR/DPC split. Rows preserve their selection across snapshots by
/// CPU index even though the row collection itself is replaced wholesale.
/// </summary>
public sealed partial class CpuPanelViewModel : ViewModelBase, IDisposable
{
    private readonly SystemLatencyMonitor.Contracts.ILatencySessionService _session;
    private readonly RefreshRateSubscriptionCoordinator _refreshSubscriptionCoordinator;
    private readonly CpuPanelProjector _projector;
    private readonly CpuRowViewModel[] _cpuRowViewModels = new CpuRowViewModel[Environment.ProcessorCount];
    private PooledReadOnlyList<CpuCoreChartViewModel>? _activeCoreChartsLease;
    private PooledReadOnlyList<CpuDriverRowViewModel>? _activeSelectedContributionsLease;
    private int _selectedCpuIndex = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState))]
    private IReadOnlyList<CpuRowViewModel> _cpuRows = Array.Empty<CpuRowViewModel>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(SelectedCpuHeadline))]
    private CpuRowViewModel? _selectedCpu;

    [ObservableProperty]
    private string _emptyStateText = "Waiting for per-CPU interrupt activity.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCoreCharts))]
    private IReadOnlyList<CpuCoreChartViewModel> _coreCharts = Array.Empty<CpuCoreChartViewModel>();

    public CpuPanelViewModel(
        SystemLatencyMonitor.Contracts.ILatencySessionService session,
        UiRefreshSettings refreshSettings,
        CpuPanelProjector projector
    )
    {
        _session = session;
        _projector = projector;
        for (var i = 0; i < _cpuRowViewModels.Length; i++)
        {
            _cpuRowViewModels[i] = new CpuRowViewModel(i);
        }

        _refreshSubscriptionCoordinator = new RefreshRateSubscriptionCoordinator(
            refreshSettings,
            BindInterruptSubscription
        );
    }

    private IDisposable BindInterruptSubscription(TimeSpan frameInterval) =>
        _session
            .InterruptEvents.Chunk(frameInterval)
            .Where(static chunk => chunk.Length > 0)
            .Select(this, static (chunk, vm) => vm._projector.AccumulateAndBuildSnapshot(chunk, vm._selectedCpuIndex))
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (snapshot, vm) => vm.ApplySnapshot(snapshot));

    public bool HasRows => CpuRows.Count > 0;

    public bool ShowEmptyState => !HasRows;

    public bool HasSelection => SelectedCpu is not null;

    public bool HasCoreCharts => CoreCharts.Count > 0;

    public string SelectedCpuHeadline =>
        SelectedCpu is null
            ? "Click a CPU row to see which drivers ran on that core."
            : $"CPU {SelectedCpu.Index}: total interrupt time {SelectedCpu.TotalInterruptMs} ms across {SelectedCpu.IsrCount + SelectedCpu.DpcCount:N0} events ({SelectedCpu.IsrCount:N0} ISR / {SelectedCpu.DpcCount:N0} DPC). Top {SelectedCpu.DriverContributions.Count} contributing drivers below.";

    partial void OnSelectedCpuChanged(CpuRowViewModel? value)
    {
        _selectedCpuIndex = value?.Index ?? -1;
    }

    private void ApplySnapshot(CpuRowsSnapshot snapshot)
    {
        var previousCoreChartsLease = _activeCoreChartsLease;
        var previousSelectedContributionsLease = _activeSelectedContributionsLease;
        var previousSelectedIndex = SelectedCpu?.Index;

        if (snapshot.Rows is not null)
        {
            for (var index = 0; index < snapshot.Rows.Count; index++)
            {
                _cpuRowViewModels[index].Apply(snapshot.Rows[index]);
            }

            snapshot.Rows.Dispose();
            if (CpuRows.Count == 0)
            {
                CpuRows = _cpuRowViewModels;
            }
        }

        _activeSelectedContributionsLease = snapshot.SelectedContributions;
        if (snapshot.CoreCharts is not null)
        {
            _activeCoreChartsLease = snapshot.CoreCharts;
            CoreCharts = snapshot.CoreCharts;
        }
        EmptyStateText = snapshot.EmptyStateText;

        if (previousSelectedIndex is { } prev)
        {
            if ((uint)prev < (uint)_cpuRowViewModels.Length)
            {
                var row = _cpuRowViewModels[prev];
                if (!ReferenceEquals(SelectedCpu, row))
                {
                    SelectedCpu = row;
                }
            }
        }

        OnPropertyChanged(nameof(SelectedCpuHeadline));
        if (snapshot.CoreCharts is not null)
        {
            DisposeCoreCharts(previousCoreChartsLease);
            previousCoreChartsLease?.Dispose();
        }

        previousSelectedContributionsLease?.Dispose();
    }

    private static void DisposeCoreCharts(IReadOnlyList<CpuCoreChartViewModel>? charts)
    {
        if (charts is null)
        {
            return;
        }

        for (var index = 0; index < charts.Count; index++)
        {
            charts[index].Dispose();
        }
    }

    public void Dispose()
    {
        _refreshSubscriptionCoordinator.Dispose();
        DisposeCoreCharts(_activeCoreChartsLease);
        _activeCoreChartsLease?.Dispose();
        _activeSelectedContributionsLease?.Dispose();
        _projector.Dispose();

        _activeCoreChartsLease = null;
        _activeSelectedContributionsLease = null;
    }
}

public sealed class CpuRowViewModel : ViewModelBase
{
    private string _totalInterruptMs = string.Empty;
    private long _isrCount;
    private string _highestIsrMs = string.Empty;
    private long _dpcCount;
    private string _highestDpcMs = string.Empty;
    private string _topDriver = string.Empty;
    private IReadOnlyList<CpuDriverRowViewModel> _driverContributions = Array.Empty<CpuDriverRowViewModel>();

    internal CpuRowViewModel(int index)
    {
        Index = index;
    }

    public int Index { get; }

    public string TotalInterruptMs
    {
        get => _totalInterruptMs;
        private set => SetProperty(ref _totalInterruptMs, value);
    }

    public long IsrCount
    {
        get => _isrCount;
        private set => SetProperty(ref _isrCount, value);
    }

    public string HighestIsrMs
    {
        get => _highestIsrMs;
        private set => SetProperty(ref _highestIsrMs, value);
    }

    public long DpcCount
    {
        get => _dpcCount;
        private set => SetProperty(ref _dpcCount, value);
    }

    public string HighestDpcMs
    {
        get => _highestDpcMs;
        private set => SetProperty(ref _highestDpcMs, value);
    }

    public string TopDriver
    {
        get => _topDriver;
        private set => SetProperty(ref _topDriver, value);
    }

    public IReadOnlyList<CpuDriverRowViewModel> DriverContributions
    {
        get => _driverContributions;
        private set => SetProperty(ref _driverContributions, value);
    }

    internal void Apply(CpuRowSnapshot snapshot)
    {
        TotalInterruptMs = snapshot.TotalInterruptMs;
        IsrCount = snapshot.IsrCount;
        HighestIsrMs = snapshot.HighestIsrMs;
        DpcCount = snapshot.DpcCount;
        HighestDpcMs = snapshot.HighestDpcMs;
        TopDriver = snapshot.TopDriver;
        DriverContributions = snapshot.DriverContributions;
    }
}

internal readonly record struct CpuRowSnapshot(
    int Index,
    string TotalInterruptMs,
    long IsrCount,
    string HighestIsrMs,
    long DpcCount,
    string HighestDpcMs,
    string TopDriver,
    IReadOnlyList<CpuDriverRowViewModel> DriverContributions
);

public sealed record CpuDriverRowViewModel(
    string Driver,
    long IsrCount,
    long DpcCount,
    string IsrMs,
    string DpcMs,
    string TotalMs,
    string PeakUs,
    string SharePercent
);

public sealed class CpuCoreChartViewModel : IDisposable
{
    private readonly PooledTrendBars _barsLease;
    private bool _disposed;

    internal CpuCoreChartViewModel(
        int index,
        string currentWindowText,
        string peakWindowText,
        string sessionTotalText,
        string sparklineToolTip,
        PooledTrendBars barsLease
    )
    {
        Index = index;
        CurrentWindowText = currentWindowText;
        PeakWindowText = peakWindowText;
        SessionTotalText = sessionTotalText;
        SparklineToolTip = sparklineToolTip;
        _barsLease = barsLease;
        Bars = barsLease;
    }

    public int Index { get; }

    public string CurrentWindowText { get; }

    public string PeakWindowText { get; }

    public string SessionTotalText { get; }

    public string SparklineToolTip { get; }

    public IReadOnlyList<TrendBarViewModel> Bars { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _barsLease.Dispose();
    }
}
