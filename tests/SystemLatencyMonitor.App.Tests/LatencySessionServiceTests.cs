using R3;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.App.Services;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.App.Tests;

public sealed class LatencySessionServiceTests
{
    [Test]
    public async Task HardFaults_RetainedSnapshotRemainsValidAfterCallbackReturns()
    {
        var runtime = new FakeLatencySessionRuntime(startResults: [true]);
        var diagnosisMonitor = new FakeDiagnosisMonitor();
        var processRegistry = new ProcessNameRegistry();
        var processNameIndex = processRegistry.Register("game.exe".AsSpan());
        await using var service = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            new DiagnosisMessageFormatter(new DriverRegistry()),
            new DriverRegistry(),
            processRegistry
        );

        IReadOnlyList<SessionProcessHardFaultSample>? retained = null;
        using var subscription = service.HardFaults.Subscribe(samples => retained = samples);

        runtime.PublishHardFaults([
            new ProcessHardFaultSample(
                42,
                processNameIndex,
                5L,
                2.5D,
                30D,
                6D,
                10D,
                12D,
                4D,
                512UL,
                1024UL,
                2048UL,
                4096UL
            ),
        ]);

        await Assert.That(retained).IsNotNull();
        await Assert.That(retained!.Count).IsEqualTo(1);
        await Assert.That(retained[0].ProcessName).IsEqualTo("game.exe");
        await Assert.That(retained[0].WindowOverheadPercent).IsEqualTo(4D);
    }

    [Test]
    public async Task SoftFaults_RetainedSnapshotRemainsValidAfterCallbackReturns()
    {
        var runtime = new FakeLatencySessionRuntime(startResults: [true]);
        var diagnosisMonitor = new FakeDiagnosisMonitor();
        var processRegistry = new ProcessNameRegistry();
        var processNameIndex = processRegistry.Register("game.exe".AsSpan());
        await using var service = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            new DiagnosisMessageFormatter(new DriverRegistry()),
            new DriverRegistry(),
            processRegistry
        );

        IReadOnlyList<SessionProcessSoftFaultSample>? retained = null;
        using var subscription = service.SoftFaults.Subscribe(samples => retained = samples);

        runtime.PublishSoftFaults([
            new ProcessSoftFaultSample(42, processNameIndex, 7L, 14D, 2L, 3L, 1L, 1L, 1024UL, 2048UL, 4096UL),
        ]);

        await Assert.That(retained).IsNotNull();
        await Assert.That(retained!.Count).IsEqualTo(1);
        await Assert.That(retained[0].ProcessName).IsEqualTo("game.exe");
        await Assert.That(retained[0].DemandZeroFaultCount).IsEqualTo(3L);
    }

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

    [Test]
    public async Task DisposeAsync_IsIdempotent_AndDisposesOwnedDiagnosisMonitorOnce()
    {
        var runtime = new FakeLatencySessionRuntime(startResults: [true]);
        var diagnosisMonitor = new FakeDiagnosisMonitor();
        var service = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            new DiagnosisMessageFormatter(new DriverRegistry()),
            new DriverRegistry(),
            new ProcessNameRegistry()
        );

        await service.DisposeAsync();
        await service.DisposeAsync();

        await Assert.That(runtime.StopCallCount).IsEqualTo(1);
        await Assert.That(runtime.DisposeCallCount).IsEqualTo(1);
        await Assert.That(diagnosisMonitor.DisposeCalls).IsEqualTo(1);
    }

    [Test]
    public async Task DisposeAsync_WhenStopThrows_StillDisposesRuntimeAndDiagnosisMonitor()
    {
        var runtime = new FakeLatencySessionRuntime(
            startResults: [true],
            stopException: new InvalidOperationException("stop failed")
        );
        var diagnosisMonitor = new FakeDiagnosisMonitor();
        var service = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            new DiagnosisMessageFormatter(new DriverRegistry()),
            new DriverRegistry(),
            new ProcessNameRegistry()
        );

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await service.DisposeAsync());
        await Assert.That(runtime.StopCallCount).IsEqualTo(1);
        await Assert.That(runtime.DisposeCallCount).IsEqualTo(1);
        await Assert.That(diagnosisMonitor.DisposeCalls).IsEqualTo(1);
    }

    private sealed class FakeLatencySessionRuntime(
        IReadOnlyList<bool> startResults,
        Exception? stopException = null,
        Exception? disposeException = null
    ) : ILatencySessionRuntime
    {
        private readonly Subject<InterruptLatencySample> _interruptLatency = new();
        private readonly Subject<IReadOnlyList<DpcSample>> _dpcSamples = new();
        private readonly Subject<IReadOnlyList<IsrSample>> _isrSamples = new();
        private readonly Subject<InterruptEventSample> _interruptEvents = new();
        private readonly Subject<IReadOnlyList<ProcessHardFaultSample>> _hardFaults = new();
        private readonly Subject<IReadOnlyList<ProcessSoftFaultSample>> _softFaults = new();
        private int _nextStartIndex;

        public int StartCallCount { get; private set; }

        public int StopCallCount { get; private set; }

        public int DisposeCallCount { get; private set; }

        public Observable<InterruptLatencySample> InterruptLatency => _interruptLatency;

        public Observable<IReadOnlyList<DpcSample>> DpcSamples => _dpcSamples;

        public Observable<IReadOnlyList<IsrSample>> IsrSamples => _isrSamples;

        public Observable<InterruptEventSample> InterruptEvents => _interruptEvents;

        public Observable<IReadOnlyList<ProcessHardFaultSample>> HardFaults => _hardFaults;

        public Observable<IReadOnlyList<ProcessSoftFaultSample>> SoftFaults => _softFaults;

        public void PublishHardFaults(IReadOnlyList<ProcessHardFaultSample> samples) => _hardFaults.OnNext(samples);

        public void PublishSoftFaults(IReadOnlyList<ProcessSoftFaultSample> samples) => _softFaults.OnNext(samples);

        public Task<bool> StartAsync(CancellationToken cancellationToken = default)
        {
            StartCallCount++;

            var index = _nextStartIndex < startResults.Count ? _nextStartIndex : startResults.Count - 1;
            _nextStartIndex++;
            return Task.FromResult(startResults[index]);
        }

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCallCount++;
            if (stopException is not null)
            {
                return Task.FromException(stopException);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            _interruptLatency.Dispose();
            _dpcSamples.Dispose();
            _isrSamples.Dispose();
            _interruptEvents.Dispose();
            _hardFaults.Dispose();
            _softFaults.Dispose();

            if (disposeException is not null)
            {
                return ValueTask.FromException(disposeException);
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeDiagnosisMonitor : IDiagnosisMonitor
    {
        private readonly Subject<DiagnosisEntry> _diagnosis = new();
        private bool _disposed;

        public int PublishHealthyStateCalls { get; private set; }

        public int DisposeCalls { get; private set; }

        public Observable<DiagnosisEntry> Diagnosis => _diagnosis;

        public void PublishHealthyState()
        {
            PublishHealthyStateCalls++;
            _diagnosis.OnNext(new DiagnosisEntry(DiagnosisLevel.Ok, 0, DiagnosisTriggerKind.Healthy));
        }

        public void Dispose()
        {
            DisposeCalls++;
            if (_disposed)
            {
                return;
            }

            _disposed = true;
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

        public void PublishHardFaults(IReadOnlyList<ProcessHardFaultSample> samples) => _hardFaults.OnNext(samples);

        public void PublishSoftFaults(IReadOnlyList<ProcessSoftFaultSample> samples) => _softFaults.OnNext(samples);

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
