using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ZLogger;

namespace SystemLatencyMonitor.App;

internal static class AsyncDisposeTimeout
{
    public static async Task<bool> DisposeAsync(
        IAsyncDisposable disposable,
        TimeSpan timeout,
        ILogger? logger = null,
        string operationName = "resource"
    )
    {
        var resolvedLogger = logger ?? NullLogger.Instance;

        try
        {
            await disposable.DisposeAsync().AsTask().WaitAsync(timeout).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            resolvedLogger.ZLogWarning(
                $"Timed out disposing {operationName} after {timeout.TotalSeconds:N0} seconds. Allowing process exit to continue."
            );
            return false;
        }
        catch (Exception ex)
        {
            resolvedLogger.ZLogError(ex, $"Disposing {operationName} failed. Allowing process exit to continue.");
            return false;
        }
    }
}
