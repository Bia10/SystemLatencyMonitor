using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Services;

internal interface ILatencySessionRuntime : IAsyncDisposable
{
    Observable<InterruptLatencySample> InterruptLatency { get; }

    Observable<IReadOnlyList<DpcSample>> DpcSamples { get; }

    Observable<IReadOnlyList<IsrSample>> IsrSamples { get; }

    Observable<InterruptEventSample> InterruptEvents { get; }

    Observable<IReadOnlyList<ProcessHardFaultSample>> HardFaults { get; }

    Observable<IReadOnlyList<ProcessSoftFaultSample>> SoftFaults { get; }

    Task<bool> StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);
}
