using Microsoft.Extensions.Logging;
using SystemLatencyMonitor.Contracts;
using ZLogger;

namespace SystemLatencyMonitor.App;

internal sealed class AppLifetimeCoordinator
{
    private static readonly TimeSpan DefaultCloseTimeout = TimeSpan.FromSeconds(2);

    private readonly SystemLatencyMonitor.Contracts.ILatencySessionService _sessionService;
    private readonly ILogger _logger;
    private readonly Action<string, Exception> _showFatalError;
    private readonly Action<Action> _postToUi;
    private readonly TimeSpan _closeTimeout;

    private int _closeReleaseRequested;
    private int _shutdownRequested;
    private int _shutdownStarted;
    private int _startupCompleted;

    public AppLifetimeCoordinator(
        SystemLatencyMonitor.Contracts.ILatencySessionService sessionService,
        ILogger logger,
        Action<string, Exception> showFatalError,
        Action<Action>? postToUi = null,
        TimeSpan? closeTimeout = null
    )
    {
        _sessionService = sessionService;
        _logger = logger;
        _showFatalError = showFatalError;
        _postToUi = postToUi ?? (static action => action());
        _closeTimeout = closeTimeout ?? DefaultCloseTimeout;
    }

    public async Task StartSessionAsync(Action<int> requestShutdown)
    {
        try
        {
            _logger.ZLogInformation($"Starting latency session after Avalonia UI initialization.");
            await _sessionService.StartAsync().ConfigureAwait(false);
            Interlocked.Exchange(ref _startupCompleted, 1);
            _logger.ZLogInformation($"Latency session started after Avalonia UI initialization.");
        }
        catch (Exception ex)
        {
            if (Volatile.Read(ref _shutdownRequested) != 0)
            {
                _logger.ZLogInformation(ex, $"Latency session startup faulted after shutdown was already requested.");
                return;
            }

            _logger.ZLogCritical(ex, $"Latency session failed during UI startup.");
            _showFatalError("SystemLatencyMonitor failed to start.", ex);
            _postToUi(() => requestShutdown(1));
        }
    }

    public async Task HandleDesktopExitAsync()
    {
        Interlocked.Exchange(ref _shutdownRequested, 1);

        if (Volatile.Read(ref _startupCompleted) == 0)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _shutdownStarted, 1, 0) != 0)
        {
            return;
        }

        try
        {
            await StopSessionOnBackgroundThreadAsync().ConfigureAwait(false);
        }
        catch
        {
            // Shutdown should not be blocked by cleanup faults here; final disposal still runs in Program.
        }
    }

    public WindowClosingDecision BeginMainWindowClosing()
    {
        Interlocked.Exchange(ref _shutdownRequested, 1);

        if (Volatile.Read(ref _closeReleaseRequested) != 0)
        {
            return WindowClosingDecision.AllowClose;
        }

        if (Volatile.Read(ref _startupCompleted) == 0)
        {
            return WindowClosingDecision.DetachHandlerAndAllowClose;
        }

        if (Interlocked.CompareExchange(ref _shutdownStarted, 1, 0) != 0)
        {
            return WindowClosingDecision.CancelClose;
        }

        return WindowClosingDecision.CancelAndBeginShutdown;
    }

    public async Task CompleteMainWindowClosingAsync()
    {
        try
        {
            await StopSessionOnBackgroundThreadAsync().WaitAsync(_closeTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Do not keep the process alive indefinitely if ETW or snapshot cleanup stalls.
        }
        catch
        {
            // Final disposal still runs later; do not leave the window permanently stuck on cleanup faults.
        }

        Interlocked.Exchange(ref _closeReleaseRequested, 1);
    }

    private Task StopSessionOnBackgroundThreadAsync() => Task.Run(() => _sessionService.StopAsync());
}

internal readonly record struct WindowClosingDecision(bool Cancel, bool DetachClosingHandler, bool BeginShutdown)
{
    public static WindowClosingDecision AllowClose => new(false, false, false);

    public static WindowClosingDecision DetachHandlerAndAllowClose => new(false, true, false);

    public static WindowClosingDecision CancelClose => new(true, false, false);

    public static WindowClosingDecision CancelAndBeginShutdown => new(true, false, true);
}
