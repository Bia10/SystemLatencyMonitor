using Avalonia.Threading;

namespace SystemLatencyMonitor.UI.Reactive;

/// <summary>
/// Static accessor for a <see cref="SynchronizationContext"/> that posts work to the Avalonia UI
/// dispatcher.
///
/// Two practical limits cap how fast the user can perceive change:
///   * Display refresh: typical panels refresh at 60/120/144/240 Hz, so the smallest visible
///     interval is 4-16 ms.
///   * Avalonia compositor: the renderer drains the dispatcher queue once per frame. Posting
///     faster than that just stacks work; the user still only sees one frame.
///
/// Hot telemetry still posts at <see cref="DispatcherPriority.Render"/> so the callback rides the
/// next render pass instead of competing with input or layout work. The actual coalescing cadence
/// is owned by <see cref="UiRefreshSettings"/> so the app can retarget 30-240 Hz monitors.
/// </summary>
public static class UiDispatcher
{
    public const int DefaultRefreshRateHz = 60;

    public static SynchronizationContext SyncContext { get; } = new AvaloniaSynchronizationContext();

    private sealed class AvaloniaSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                d(state);
                return;
            }

            Dispatcher.UIThread.Post(() => d(state), DispatcherPriority.Render);
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                d(state);
                return;
            }

            Dispatcher.UIThread.Invoke(() => d(state));
        }

        public override SynchronizationContext CreateCopy() => this;
    }
}
