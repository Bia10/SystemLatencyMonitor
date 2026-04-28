using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

public sealed partial class InterruptStateSectionViewModel : ViewModelBase, IDisposable
{
    private readonly Observable<SessionInterruptEvent> _interruptEvents;
    private readonly DashboardStateProjector _projector;
    private readonly RefreshRateSubscriptionCoordinator _refreshSubscriptionCoordinator;

    [ObservableProperty]
    private double _latestIsrUs;

    [ObservableProperty]
    private double _latestDpcUs;

    [ObservableProperty]
    private double _peakIsrRoutineUs;

    [ObservableProperty]
    private string _highestIsrRoutineSummary = "Waiting for ISR events.";

    [ObservableProperty]
    private long _sessionIsrCount;

    [ObservableProperty]
    private double _sessionIsrMilliseconds;

    [ObservableProperty]
    private double _peakDpcRoutineUs;

    [ObservableProperty]
    private string _highestDpcRoutineSummary = "Waiting for DPC events.";

    [ObservableProperty]
    private long _sessionDpcCount;

    [ObservableProperty]
    private double _sessionDpcMilliseconds;

    public InterruptStateSectionViewModel(
        Observable<SessionInterruptEvent> interruptEvents,
        UiRefreshSettings refreshSettings,
        DashboardStateProjector projector
    )
    {
        _interruptEvents = interruptEvents;
        _projector = projector;
        DpcTrend = new MetricTrendViewModel(
            "DPC live trend",
            "us",
            "Waiting for live DPC events.",
            "DPC events",
            250D,
            severityProfile: TrendBarSeverityProfile.InterruptExecutionMicroseconds
        );
        IsrTrend = new MetricTrendViewModel(
            "ISR live trend",
            "us",
            "Waiting for live ISR events.",
            "ISR events",
            100D,
            severityProfile: TrendBarSeverityProfile.InterruptExecutionMicroseconds
        );
        _refreshSubscriptionCoordinator = new RefreshRateSubscriptionCoordinator(
            refreshSettings,
            BindInterruptSubscription
        );
    }

    public event Action<long>? ActivityObserved;

    public MetricTrendViewModel DpcTrend { get; }

    public MetricTrendViewModel IsrTrend { get; }

    private IDisposable BindInterruptSubscription(TimeSpan frameInterval) =>
        _interruptEvents
            .Chunk(frameInterval)
            .Where(static chunk => chunk.Length > 0)
            .Select(this, static (chunk, vm) => vm.PrepareInterruptState(chunk))
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (state, vm) => vm.ApplyInterruptState(state));

    public void Dispose()
    {
        _refreshSubscriptionCoordinator.Dispose();
        DpcTrend.Dispose();
        IsrTrend.Dispose();
    }

    private InterruptState PrepareInterruptState(SessionInterruptEvent[] chunk)
    {
        var hasIsr = false;
        var hasDpc = false;
        var latestIsrUs = 0D;
        var latestDpcUs = 0D;
        MetricTrendSnapshot isrSnapshot = default;
        MetricTrendSnapshot dpcSnapshot = default;

        for (var i = 0; i < chunk.Length; i++)
        {
            var ev = chunk[i];
            switch (ev.Kind)
            {
                case SessionInterruptKind.Isr:
                    _projector.ApplyIsrEvent(ev);
                    IsrTrend.AppendSample(ev.DurationMicroseconds);
                    latestIsrUs = ev.DurationMicroseconds;
                    hasIsr = true;
                    break;

                case SessionInterruptKind.Dpc:
                    _projector.ApplyDpcEvent(ev);
                    DpcTrend.AppendSample(ev.DurationMicroseconds);
                    latestDpcUs = ev.DurationMicroseconds;
                    hasDpc = true;
                    break;
            }
        }

        if (hasIsr)
        {
            isrSnapshot = IsrTrend.CreateDisplaySnapshot(string.Empty);
            isrSnapshot = isrSnapshot with
            {
                DetailText = _projector.FormatIsrTrendDetail(latestIsrUs, isrSnapshot.PeakValueText),
            };
        }

        if (hasDpc)
        {
            dpcSnapshot = DpcTrend.CreateDisplaySnapshot(string.Empty);
            dpcSnapshot = dpcSnapshot with
            {
                DetailText = _projector.FormatDpcTrendDetail(latestDpcUs, dpcSnapshot.PeakValueText),
            };
        }

        return new InterruptState(hasIsr, latestIsrUs, isrSnapshot, hasDpc, latestDpcUs, dpcSnapshot);
    }

    private void ApplyInterruptState(InterruptState state)
    {
        if (state.HasIsr)
        {
            LatestIsrUs = state.LatestIsrUs;
            PeakIsrRoutineUs = _projector.PeakIsrUs;
            HighestIsrRoutineSummary = _projector.FormatIsrRoutineSummary();
            SessionIsrCount = _projector.TotalIsrCount;
            SessionIsrMilliseconds = _projector.TotalIsrMilliseconds;
            IsrTrend.ApplySnapshot(state.IsrSnapshot);
        }

        if (state.HasDpc)
        {
            LatestDpcUs = state.LatestDpcUs;
            PeakDpcRoutineUs = _projector.PeakDpcUs;
            HighestDpcRoutineSummary = _projector.FormatDpcRoutineSummary();
            SessionDpcCount = _projector.TotalDpcCount;
            SessionDpcMilliseconds = _projector.TotalDpcMilliseconds;
            DpcTrend.ApplySnapshot(state.DpcSnapshot);
        }

        ActivityObserved?.Invoke(Stopwatch.GetTimestamp());
    }

    private readonly record struct InterruptState(
        bool HasIsr,
        double LatestIsrUs,
        MetricTrendSnapshot IsrSnapshot,
        bool HasDpc,
        double LatestDpcUs,
        MetricTrendSnapshot DpcSnapshot
    );
}
