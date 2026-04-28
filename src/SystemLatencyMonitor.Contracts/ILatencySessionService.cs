using R3;

namespace SystemLatencyMonitor.Contracts;

public interface ILatencySessionService : IAsyncDisposable
{
    Observable<SessionLatencySample> InterruptLatency { get; }

    Observable<SessionInterruptEvent> InterruptEvents { get; }

    Observable<IReadOnlyList<SessionProcessHardFaultSample>> HardFaults { get; }

    Observable<IReadOnlyList<SessionProcessSoftFaultSample>> SoftFaults { get; }

    Observable<SessionDiagnosis> Diagnosis { get; }

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);
}
