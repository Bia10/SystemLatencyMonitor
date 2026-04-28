namespace SystemLatencyMonitor.Analysis.Aggregators;

internal sealed class WindowedAggregationPump : IAsyncDisposable
{
    private readonly TimeSpan _window;
    private readonly Action _tick;
    private readonly CancellationTokenSource _disposeCts = new();
    private volatile Task? _pump;
    private int _started;

    public WindowedAggregationPump(TimeSpan window, Action tick)
    {
        _window = window;
        _tick = tick;
    }

    public void EnsureStarted()
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
        {
            _pump = RunAsync(_disposeCts.Token);
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_window);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                _tick();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        await (_pump ?? Task.CompletedTask).ConfigureAwait(false);
        _disposeCts.Dispose();
    }
}
