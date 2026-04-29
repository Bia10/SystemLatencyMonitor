using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Services;

internal sealed class LatencySessionService : ILatencySessionService
{
    private readonly LatencySessionController _controller;
    private readonly LatencySessionStreamAdapter _streamAdapter;

    public LatencySessionService(
        ILatencySessionRuntime runtime,
        IDiagnosisMonitor diagnosisMonitor,
        IDiagnosisMessageFormatter diagnosisFormatter,
        IDriverRegistry driverRegistry,
        IProcessNameRegistry processRegistry,
        ILoggerFactory? loggerFactory = null
    )
    {
        loggerFactory ??= NullLoggerFactory.Instance;
        _controller = new LatencySessionController(
            runtime,
            diagnosisMonitor,
            loggerFactory.CreateLogger<LatencySessionController>()
        );
        _streamAdapter = new LatencySessionStreamAdapter(
            runtime,
            diagnosisMonitor,
            diagnosisFormatter,
            driverRegistry,
            processRegistry
        );
    }

    public Observable<SessionLatencySample> InterruptLatency => _streamAdapter.InterruptLatency;

    public Observable<SessionInterruptEvent> InterruptEvents => _streamAdapter.InterruptEvents;

    public Observable<IReadOnlyList<SessionProcessHardFaultSample>> HardFaults => _streamAdapter.HardFaults;

    public Observable<IReadOnlyList<SessionProcessSoftFaultSample>> SoftFaults => _streamAdapter.SoftFaults;

    public Observable<SessionDiagnosis> Diagnosis => _streamAdapter.Diagnosis;

    public Task StartAsync() => StartAsync(CancellationToken.None);

    public Task StartAsync(CancellationToken cancellationToken) => _controller.StartAsync(cancellationToken);

    public Task StopAsync() => StopAsync(CancellationToken.None);

    public Task StopAsync(CancellationToken cancellationToken) => _controller.StopAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _controller.StopAsync().ConfigureAwait(false);
        _streamAdapter.Dispose();
        await _controller.DisposeAsync().ConfigureAwait(false);
    }
}
