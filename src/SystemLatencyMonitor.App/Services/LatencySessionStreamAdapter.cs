using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Services;

internal sealed class LatencySessionStreamAdapter : IDisposable
{
    private readonly IDiagnosisMessageFormatter _diagnosisFormatter;
    private readonly IDriverRegistry _driverRegistry;
    private readonly IProcessNameRegistry _processRegistry;
    private readonly Subject<SessionLatencySample> _sessionLatency = new();
    private readonly Subject<SessionInterruptEvent> _sessionInterruptEvents = new();
    private readonly Subject<IReadOnlyList<SessionProcessHardFaultSample>> _sessionHardFaults = new();
    private readonly Subject<IReadOnlyList<SessionProcessSoftFaultSample>> _sessionSoftFaults = new();
    private readonly Subject<SessionDiagnosis> _sessionDiagnosis = new();
    private readonly IDisposable _latencySubscription;
    private readonly IDisposable _interruptEventSubscription;
    private readonly IDisposable _hardFaultSubscription;
    private readonly IDisposable _softFaultSubscription;
    private readonly IDisposable _diagnosisSubscription;

    private bool _disposed;

    public LatencySessionStreamAdapter(
        ILatencySessionRuntime runtime,
        IDiagnosisMonitor diagnosisMonitor,
        IDiagnosisMessageFormatter diagnosisFormatter,
        IDriverRegistry driverRegistry,
        IProcessNameRegistry processRegistry
    )
    {
        _diagnosisFormatter = diagnosisFormatter;
        _driverRegistry = driverRegistry;
        _processRegistry = processRegistry;

        _latencySubscription = runtime.InterruptLatency.Subscribe(OnLatencySample);
        _interruptEventSubscription = runtime.InterruptEvents.Subscribe(OnInterruptEvent);
        _hardFaultSubscription = runtime.HardFaults.Subscribe(OnHardFaults);
        _softFaultSubscription = runtime.SoftFaults.Subscribe(OnSoftFaults);
        _diagnosisSubscription = diagnosisMonitor.Diagnosis.Subscribe(OnDiagnosis);
    }

    public Observable<SessionLatencySample> InterruptLatency => _sessionLatency;

    public Observable<SessionInterruptEvent> InterruptEvents => _sessionInterruptEvents;

    public Observable<IReadOnlyList<SessionProcessHardFaultSample>> HardFaults => _sessionHardFaults;

    public Observable<IReadOnlyList<SessionProcessSoftFaultSample>> SoftFaults => _sessionSoftFaults;

    public Observable<SessionDiagnosis> Diagnosis => _sessionDiagnosis;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _latencySubscription.Dispose();
        _interruptEventSubscription.Dispose();
        _hardFaultSubscription.Dispose();
        _softFaultSubscription.Dispose();
        _diagnosisSubscription.Dispose();
        _sessionLatency.OnCompleted();
        _sessionInterruptEvents.OnCompleted();
        _sessionHardFaults.OnCompleted();
        _sessionSoftFaults.OnCompleted();
        _sessionDiagnosis.OnCompleted();
        _sessionLatency.Dispose();
        _sessionInterruptEvents.Dispose();
        _sessionHardFaults.Dispose();
        _sessionSoftFaults.Dispose();
        _sessionDiagnosis.Dispose();
    }

    private void OnLatencySample(InterruptLatencySample sample)
    {
        _sessionLatency.OnNext(SessionSampleMapper.MapLatencySample(sample));
    }

    private void OnInterruptEvent(InterruptEventSample sample)
    {
        _sessionInterruptEvents.OnNext(SessionSampleMapper.MapInterruptEvent(sample, _driverRegistry));
    }

    private void OnHardFaults(IReadOnlyList<ProcessHardFaultSample> samples)
    {
        using var mapped = SessionSampleMapper.MapHardFaults(samples, _processRegistry);
        _sessionHardFaults.OnNext(mapped);
    }

    private void OnSoftFaults(IReadOnlyList<ProcessSoftFaultSample> samples)
    {
        using var mapped = SessionSampleMapper.MapSoftFaults(samples, _processRegistry);
        _sessionSoftFaults.OnNext(mapped);
    }

    private void OnDiagnosis(DiagnosisEntry diagnosis)
    {
        _sessionDiagnosis.OnNext(SessionSampleMapper.MapDiagnosis(diagnosis, _diagnosisFormatter));
    }
}
