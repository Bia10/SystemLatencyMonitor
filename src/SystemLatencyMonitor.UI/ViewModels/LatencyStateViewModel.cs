using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

public sealed partial class LatencyStateViewModel : ViewModelBase, IDisposable
{
    private readonly Observable<SessionLatencySample> _interruptLatency;
    private readonly RefreshRateSubscriptionCoordinator _refreshSubscriptionCoordinator;

    [ObservableProperty]
    private double _currentLatencyUs;

    [ObservableProperty]
    private double _peakLatencyUs;

    public LatencyStateViewModel(Observable<SessionLatencySample> interruptLatency, UiRefreshSettings refreshSettings)
    {
        _interruptLatency = interruptLatency;
        LatencyTrend = new MetricTrendViewModel(
            "ISR-derived latency proxy",
            "us",
            "Waiting for ISR-derived latency samples.",
            "ISR-derived samples",
            250D,
            severityProfile: TrendBarSeverityProfile.InterruptLatencyMicroseconds
        );
        _refreshSubscriptionCoordinator = new RefreshRateSubscriptionCoordinator(
            refreshSettings,
            BindLatencySubscription
        );
    }

    public event Action<long>? ActivityObserved;

    public MetricTrendViewModel LatencyTrend { get; }

    private IDisposable BindLatencySubscription(TimeSpan frameInterval) =>
        _interruptLatency
            .Chunk(frameInterval)
            .Where(static chunk => chunk.Length > 0)
            .Select(this, static (chunk, vm) => vm.PrepareLatencyState(chunk))
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (state, vm) => vm.ApplyLatencyState(state));

    public void Dispose()
    {
        _refreshSubscriptionCoordinator.Dispose();
        LatencyTrend.Dispose();
    }

    private LatencyState PrepareLatencyState(SessionLatencySample[] chunk)
    {
        var last = chunk[chunk.Length - 1];
        for (var i = 0; i < chunk.Length; i++)
        {
            LatencyTrend.AppendSample(chunk[i].CurrentMicroseconds);
        }

        var snapshot = LatencyTrend.CreateDisplaySnapshot(string.Empty);
        snapshot = snapshot with
        {
            DetailText = FormatTrendDetailText(last.CurrentMicroseconds, last.PeakMicroseconds, snapshot.PeakValueText),
        };

        return new LatencyState(last, snapshot);
    }

    internal static string FormatTrendDetailText(double currentUs, double sessionPeakUs, string snapshotPeakText) =>
        $"Current {currentUs:N3} us. Window peak {snapshotPeakText}. Session peak {sessionPeakUs:N3} us. Derived from raw ISR duration, not independent end-to-end interrupt latency.";

    private void ApplyLatencyState(LatencyState state)
    {
        CurrentLatencyUs = state.Sample.CurrentMicroseconds;
        PeakLatencyUs = state.Sample.PeakMicroseconds;
        LatencyTrend.ApplySnapshot(state.Snapshot);
        ActivityObserved?.Invoke(Stopwatch.GetTimestamp());
    }

    private readonly record struct LatencyState(SessionLatencySample Sample, MetricTrendSnapshot Snapshot);
}
