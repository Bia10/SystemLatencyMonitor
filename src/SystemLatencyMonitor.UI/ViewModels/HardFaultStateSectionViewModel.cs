using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

public sealed partial class HardFaultStateSectionViewModel : ViewModelBase, IDisposable
{
    private readonly DashboardStateProjector _projector;
    private readonly IDisposable _hardFaultSubscription;

    [ObservableProperty]
    private double _currentHardFaultStallMs;

    [ObservableProperty]
    private double _sessionHardFaultStallMs;

    [ObservableProperty]
    private double _peakHardFaultStallMs;

    [ObservableProperty]
    private string _hardFaultWindowText = "Latest active window 0.000 ms. Peak window 0.000 ms.";

    [ObservableProperty]
    private long _currentHardFaultCount;

    [ObservableProperty]
    private long _sessionHardFaultCount;

    [ObservableProperty]
    private string _mostStallingProcessName = "Waiting for process-attributed hard-fault activity.";

    [ObservableProperty]
    private string _mostStallingProcessDetails =
        "The summary will pin the process with the highest accumulated hard-fault stall once attributed hard faults arrive.";

    public HardFaultStateSectionViewModel(
        Observable<IReadOnlyList<SessionProcessHardFaultSample>> hardFaults,
        DashboardStateProjector projector
    )
    {
        _projector = projector;
        HardFaultTrend = new MetricTrendViewModel(
            "Hard-fault stall trend",
            "ms",
            "Waiting for hard-fault aggregation windows.",
            "hard-fault windows",
            1D,
            showDetailText: true
        );
        _hardFaultSubscription = hardFaults
            .Select(this, static (samples, vm) => vm.PrepareHardFaultState(samples))
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (state, vm) => vm.ApplyHardFaultState(state));
    }

    public event Action<long>? ActivityObserved;

    public MetricTrendViewModel HardFaultTrend { get; }

    internal static string FormatTrendDetailText(double currentStallMs) =>
        $"Current {currentStallMs:N3} ms. Rolling history of per-window hard-fault stall totals.";

    public void Dispose()
    {
        _hardFaultSubscription.Dispose();
        HardFaultTrend.Dispose();
    }

    private HardFaultState PrepareHardFaultState(IReadOnlyList<SessionProcessHardFaultSample> samples)
    {
        var acc = _projector.AccumulateHardFaultSamples(samples);

        var snapshot = HardFaultTrend.PrepareNextSample(acc.TotalStallMs, FormatTrendDetailText(acc.TotalStallMs));

        return new HardFaultState(
            acc.TotalStallMs,
            acc.TotalFaultCount,
            _projector.FormatMostStallingProcessName(),
            _projector.FormatMostStallingProcessDetails(),
            snapshot
        );
    }

    private void ApplyHardFaultState(HardFaultState state)
    {
        CurrentHardFaultStallMs = state.CurrentStallMs;
        CurrentHardFaultCount = state.CurrentFaultCount;
        SessionHardFaultCount += state.CurrentFaultCount;
        MostStallingProcessName = state.MostStallingProcessName;
        MostStallingProcessDetails = state.MostStallingProcessDetails;
        PeakHardFaultStallMs = Math.Max(PeakHardFaultStallMs, state.CurrentStallMs);
        SessionHardFaultStallMs += state.CurrentStallMs;
        _projector.UpdateLatestActiveHardFaultWindow(state.CurrentStallMs);
        HardFaultWindowText = _projector.FormatHardFaultWindowText(PeakHardFaultStallMs);
        HardFaultTrend.ApplySnapshot(state.Snapshot);
        ActivityObserved?.Invoke(Stopwatch.GetTimestamp());
    }

    private readonly record struct HardFaultState(
        double CurrentStallMs,
        long CurrentFaultCount,
        string MostStallingProcessName,
        string MostStallingProcessDetails,
        MetricTrendSnapshot Snapshot
    );
}
