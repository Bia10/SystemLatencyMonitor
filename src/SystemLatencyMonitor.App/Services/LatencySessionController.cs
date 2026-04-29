using Microsoft.Extensions.Logging;
using R3;
using SystemLatencyMonitor.Domain;
using ZLogger;

namespace SystemLatencyMonitor.App.Services;

internal sealed class LatencySessionController : IAsyncDisposable
{
    private readonly ILatencySessionRuntime _runtime;
    private readonly IDiagnosisMonitor _diagnosisMonitor;
    private readonly ILogger<LatencySessionController> _logger;

    public LatencySessionController(
        ILatencySessionRuntime runtime,
        IDiagnosisMonitor diagnosisMonitor,
        ILogger<LatencySessionController> logger
    )
    {
        _runtime = runtime;
        _diagnosisMonitor = diagnosisMonitor;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.ZLogInformation($"Starting latency session runtime.");

        try
        {
            if (await _runtime.StartAsync(cancellationToken).ConfigureAwait(false))
            {
                _diagnosisMonitor.PublishHealthyState();
                _logger.ZLogInformation($"Latency session runtime started successfully.");
                return;
            }

            _logger.ZLogWarning($"Latency session runtime reported a non-started state.");
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Latency session startup failed.");
            throw;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        _logger.ZLogInformation($"Stopping latency session runtime.");
        await _runtime.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        _logger.ZLogInformation($"Disposing latency session service.");
        _diagnosisMonitor.Dispose();
        await _runtime.DisposeAsync().ConfigureAwait(false);
        _logger.ZLogInformation($"Latency session service disposed.");
    }
}
