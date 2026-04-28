using R3;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.App.Services;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Tests;

public sealed class LatencySessionServiceTests
{
    [Test]
    public async Task StartAsync_PublishesHealthyStateOnlyWhenRuntimeStarts()
    {
        var runtime = new FakeLatencySessionRuntime(startResults: [true, false]);
        var diagnosisMonitor = new FakeDiagnosisMonitor();
        await using var service = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            new DiagnosisMessageFormatter(new DriverRegistry()),
            new DriverRegistry(),
            new ProcessNameRegistry()
        );

        await service.StartAsync();
        await service.StartAsync();

        await Assert.That(runtime.StartCallCount).IsEqualTo(2);
        await Assert.That(diagnosisMonitor.PublishHealthyStateCalls).IsEqualTo(1);
    }

    [Test]
    public async Task StartAsync_DoesNotPublishHealthyStateWhenRuntimeThrows()
    {
        var runtime = new ThrowingLatencySessionRuntime();
        var diagnosisMonitor = new FakeDiagnosisMonitor();
        await using var service = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            new DiagnosisMessageFormatter(new DriverRegistry()),
            new DriverRegistry(),
            new ProcessNameRegistry()
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync());
        await Assert.That(diagnosisMonitor.PublishHealthyStateCalls).IsEqualTo(0);
    }

    private sealed class FakeLatencySessionRuntime(IReadOnlyList<bool> startResults) : ILatencySessionRuntime
    {
        private readonly Subject<InterruptLatencySample> _interruptLatency = new();
        private readonly Subject<IReadOnlyList<DpcSample>> _dpcSamples = new();
        private readonly Subject<IReadOnlyList<IsrSample>> _isrSamples = new();
        private readonly Subject<InterruptEventSample> _interruptEvents = new();
        private readonly Subject<IReadOnlyList<ProcessHardFaultSample>> _hardFaults = new();
        private readonly Subject<IReadOnlyList<ProcessSoftFaultSample>> _softFaults = new();
        private int _nextStartIndex;

        public int StartCallCount { get; private set; }

        public Observable<InterruptLatencySample> InterruptLatency => _interruptLatency;

        public Observable<IReadOnlyList<DpcSample>> DpcSamples => _dpcSamples;

        public Observable<IReadOnlyList<IsrSample>> IsrSamples => _isrSamples;

        public Observable<InterruptEventSample> InterruptEvents => _interruptEvents;

        public Observable<IReadOnlyList<ProcessHardFaultSample>> HardFaults => _hardFaults;

        public Observable<IReadOnlyList<ProcessSoftFaultSample>> SoftFaults => _softFaults;

        public Task<bool> StartAsync(CancellationToken cancellationToken = default)
        {
            StartCallCount++;

            var index = _nextStartIndex < startResults.Count ? _nextStartIndex : startResults.Count - 1;
            _nextStartIndex++;
            return Task.FromResult(startResults[index]);
        }

        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            _interruptLatency.Dispose();
            _dpcSamples.Dispose();
            _isrSamples.Dispose();
            _interruptEvents.Dispose();
            _hardFaults.Dispose();
            _softFaults.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeDiagnosisMonitor : IDiagnosisMonitor
    {
        private readonly Subject<DiagnosisEntry> _diagnosis = new();

        public int PublishHealthyStateCalls { get; private set; }

        public Observable<DiagnosisEntry> Diagnosis => _diagnosis;

        public void PublishHealthyState()
        {
            PublishHealthyStateCalls++;
            _diagnosis.OnNext(new DiagnosisEntry(DiagnosisLevel.Ok, 0, DiagnosisTriggerKind.Healthy));
        }

        public void Dispose()
        {
            _diagnosis.OnCompleted();
            _diagnosis.Dispose();
        }
    }

    private sealed class ThrowingLatencySessionRuntime : ILatencySessionRuntime
    {
        private readonly Subject<InterruptLatencySample> _interruptLatency = new();
        private readonly Subject<IReadOnlyList<DpcSample>> _dpcSamples = new();
        private readonly Subject<IReadOnlyList<IsrSample>> _isrSamples = new();
        private readonly Subject<InterruptEventSample> _interruptEvents = new();
        private readonly Subject<IReadOnlyList<ProcessHardFaultSample>> _hardFaults = new();
        private readonly Subject<IReadOnlyList<ProcessSoftFaultSample>> _softFaults = new();

        public Observable<InterruptLatencySample> InterruptLatency => _interruptLatency;

        public Observable<IReadOnlyList<DpcSample>> DpcSamples => _dpcSamples;

        public Observable<IReadOnlyList<IsrSample>> IsrSamples => _isrSamples;

        public Observable<InterruptEventSample> InterruptEvents => _interruptEvents;

        public Observable<IReadOnlyList<ProcessHardFaultSample>> HardFaults => _hardFaults;

        public Observable<IReadOnlyList<ProcessSoftFaultSample>> SoftFaults => _softFaults;

        public Task<bool> StartAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<bool>(new InvalidOperationException("boom"));

        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            _interruptLatency.Dispose();
            _dpcSamples.Dispose();
            _isrSamples.Dispose();
            _interruptEvents.Dispose();
            _hardFaults.Dispose();
            _softFaults.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
