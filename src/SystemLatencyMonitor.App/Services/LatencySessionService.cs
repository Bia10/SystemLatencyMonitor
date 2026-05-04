using System.Runtime.ExceptionServices;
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
    private readonly IDiagnosisMonitor _diagnosisMonitor;
    private int _disposeStarted;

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
        _diagnosisMonitor = diagnosisMonitor;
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
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            return;
        }

        List<Exception>? exceptions = null;

        try
        {
            await _controller.StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            (exceptions ??= []).Add(ex);
        }

        try
        {
            _streamAdapter.Dispose();
        }
        catch (Exception ex)
        {
            (exceptions ??= []).Add(ex);
        }

        try
        {
            await _controller.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            (exceptions ??= []).Add(ex);
        }

        try
        {
            _diagnosisMonitor.Dispose();
        }
        catch (Exception ex)
        {
            (exceptions ??= []).Add(ex);
        }

        if (exceptions is null)
        {
            return;
        }

        if (exceptions.Count == 1)
        {
            ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
        }

        throw new AggregateException(exceptions);
    }
}
