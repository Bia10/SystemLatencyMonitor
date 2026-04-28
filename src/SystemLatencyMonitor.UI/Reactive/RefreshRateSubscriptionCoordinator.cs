using R3;

namespace SystemLatencyMonitor.UI.Reactive;

internal sealed class RefreshRateSubscriptionCoordinator : IDisposable
{
    private readonly UiRefreshSettings _settings;
    private readonly Func<TimeSpan, IDisposable> _bindSubscription;
    private readonly Action? _onRefreshRateChanged;
    private readonly IDisposable _refreshSettingsSubscription;
    private IDisposable? _subscription;

    public RefreshRateSubscriptionCoordinator(
        UiRefreshSettings settings,
        Func<TimeSpan, IDisposable> bindSubscription,
        Action? onRefreshRateChanged = null
    )
    {
        _settings = settings;
        _bindSubscription = bindSubscription;
        _onRefreshRateChanged = onRefreshRateChanged;

        Rebind();
        _refreshSettingsSubscription = settings.Updates.Subscribe(
            this,
            static (_, coordinator) => coordinator.HandleRefreshRateChange()
        );
    }

    private void HandleRefreshRateChange()
    {
        _onRefreshRateChanged?.Invoke();
        Rebind();
    }

    private void Rebind()
    {
        _subscription?.Dispose();
        _subscription = _bindSubscription(_settings.FrameInterval);
    }

    public void Dispose()
    {
        _refreshSettingsSubscription.Dispose();
        _subscription?.Dispose();
    }
}
