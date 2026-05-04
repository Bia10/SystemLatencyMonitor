using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.App.Services;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Etw;
using SystemLatencyMonitor.Kernel.Latency;
using SystemLatencyMonitor.Kernel.PageFaults;
using SystemLatencyMonitor.Kernel.Symbols;

namespace SystemLatencyMonitor.App.Tests;

public sealed class LiveLatencySessionRuntimeTests
{
    [Test]
    public async Task StopAsync_WaitsForInFlightStartBeforeStoppingRuntime()
    {
        await using var harness = new RuntimeHarness(throwOnStart: false);

        var startTask = harness.Runtime.StartAsync();
        await harness.EtwSession.StartEntered;
        await harness.ProcessSnapshotRunner.RunEntered;

        var stopTask = harness.Runtime.StopAsync();

        await Assert.That(stopTask.IsCompleted).IsFalse();

        harness.EtwSession.AllowStartCompletion();

        await startTask;
        await stopTask;
        await harness.ProcessSnapshotRunner.RunExited;

        await Assert.That(harness.EtwSession.StartCallCount).IsEqualTo(1);
        await Assert.That(harness.EtwSession.StopCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task DisposeAsync_DuringFailingStart_CleansUpWithoutRacingSharedState()
    {
        await using var harness = new RuntimeHarness(throwOnStart: true);

        var startTask = harness.Runtime.StartAsync();
        await harness.EtwSession.StartEntered;
        await harness.ProcessSnapshotRunner.RunEntered;

        var disposeTask = harness.Runtime.DisposeAsync().AsTask();

        await Assert.That(disposeTask.IsCompleted).IsFalse();

        harness.EtwSession.AllowStartCompletion();

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await startTask);
        await disposeTask;
        await harness.ProcessSnapshotRunner.RunExited;

        await Assert.That(harness.EtwSession.StopCallCount).IsEqualTo(0);
        await Assert.That(harness.ProcessSnapshotRunner.DisposeCallCount).IsEqualTo(1);
        await Assert.That(harness.EtwSession.DisposeCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task StopAsync_DisposesSessionMemoryLease()
    {
        var memoryPolicy = new TrackingSessionMemoryPolicy();
        await using var harness = new RuntimeHarness(throwOnStart: false, memoryPolicy);

        var startTask = harness.Runtime.StartAsync();
        await harness.EtwSession.StartEntered;
        await harness.ProcessSnapshotRunner.RunEntered;
        harness.EtwSession.AllowStartCompletion();

        await startTask;
        await harness.Runtime.StopAsync();

        await Assert.That(memoryPolicy.EnterCallCount).IsEqualTo(1);
        await Assert.That(memoryPolicy.DisposeCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task StartAsync_EntersSessionMemoryPolicyOnlyAfterStartupCompletes()
    {
        var memoryPolicy = new TrackingSessionMemoryPolicy();
        await using var harness = new RuntimeHarness(throwOnStart: false, memoryPolicy);

        var startTask = harness.Runtime.StartAsync();
        await harness.EtwSession.StartEntered;
        await harness.ProcessSnapshotRunner.RunEntered;

        await Assert.That(memoryPolicy.EnterCallCount).IsEqualTo(0);

        harness.EtwSession.AllowStartCompletion();

        await startTask;

        await Assert.That(memoryPolicy.EnterCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task StartAsync_DoesNotKeepCallerCancellationLinkedToActiveSession()
    {
        await using var harness = new RuntimeHarness(throwOnStart: false);
        using var startCts = new CancellationTokenSource();

        var startTask = harness.Runtime.StartAsync(startCts.Token);
        await harness.EtwSession.StartEntered;
        await harness.ProcessSnapshotRunner.RunEntered;
        harness.EtwSession.AllowStartCompletion();

        var started = await startTask;

        await Assert.That(started).IsTrue();

        startCts.Cancel();

        await Task.Delay(50);
        await Assert.That(harness.ProcessSnapshotRunner.RunExited.IsCompleted).IsFalse();

        await harness.Runtime.StopAsync();
        await harness.ProcessSnapshotRunner.RunExited;

        await Assert.That(harness.EtwSession.StopCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task DisposeAsync_WhenOneDependencyDisposalThrows_StillDisposesRemainingDependencies()
    {
        var etwSession = new ControlledKernelEtwSession(throwOnStart: false);
        var processSnapshotRunner = new ControlledProcessSnapshotRunner();
        var latencySampler = new TrackingInterruptLatencySampler();
        var dpcAggregator = new TrackingDpcAggregator(new InvalidOperationException("dpc dispose failed"));
        var isrAggregator = new TrackingIsrAggregator();
        var interruptEventAggregator = new TrackingInterruptEventAggregator();
        var hardFaultAggregator = new TrackingHardFaultAggregator();
        var softFaultAggregator = new TrackingSoftFaultAggregator();
        var runtime = new LiveLatencySessionRuntime(
            etwSession,
            processSnapshotRunner,
            latencySampler,
            dpcAggregator,
            isrAggregator,
            interruptEventAggregator,
            hardFaultAggregator,
            softFaultAggregator
        );

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await runtime.DisposeAsync());

        await Assert.That(interruptEventAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(isrAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(dpcAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(hardFaultAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(softFaultAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(latencySampler.DisposeCallCount).IsEqualTo(1);
        await Assert.That(processSnapshotRunner.DisposeCallCount).IsEqualTo(1);
        await Assert.That(etwSession.DisposeCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task DisposeAsync_WhenCalledTwice_ReusesCompletedDisposeTask()
    {
        var etwSession = new ControlledKernelEtwSession(throwOnStart: false);
        var processSnapshotRunner = new ControlledProcessSnapshotRunner();
        var latencySampler = new TrackingInterruptLatencySampler();
        var dpcAggregator = new TrackingDpcAggregator();
        var isrAggregator = new TrackingIsrAggregator();
        var interruptEventAggregator = new TrackingInterruptEventAggregator();
        var hardFaultAggregator = new TrackingHardFaultAggregator();
        var softFaultAggregator = new TrackingSoftFaultAggregator();
        var runtime = new LiveLatencySessionRuntime(
            etwSession,
            processSnapshotRunner,
            latencySampler,
            dpcAggregator,
            isrAggregator,
            interruptEventAggregator,
            hardFaultAggregator,
            softFaultAggregator
        );

        await runtime.DisposeAsync();
        await runtime.DisposeAsync();

        await Assert.That(interruptEventAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(isrAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(dpcAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(hardFaultAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(softFaultAggregator.DisposeCallCount).IsEqualTo(1);
        await Assert.That(latencySampler.DisposeCallCount).IsEqualTo(1);
        await Assert.That(processSnapshotRunner.DisposeCallCount).IsEqualTo(1);
        await Assert.That(etwSession.DisposeCallCount).IsEqualTo(1);
    }

    private sealed class RuntimeHarness : IAsyncDisposable
    {
        private readonly Subject<RawDpcEvent> _dpcEvents = new();
        private readonly Subject<RawIsrEvent> _isrEvents = new();
        private readonly Subject<RawHardFaultEvent> _hardFaultEvents = new();
        private readonly Subject<RawSoftPageFaultEvent> _softFaultEvents = new();
        private readonly InterruptLatencySampler _latencySampler;
        private readonly DpcAggregator _dpcAggregator;
        private readonly IsrAggregator _isrAggregator;
        private readonly InterruptEventAggregator _interruptEventAggregator;
        private readonly HardFaultAggregator _hardFaultAggregator;
        private readonly SoftFaultAggregator _softFaultAggregator;

        public RuntimeHarness(bool throwOnStart, ISessionMemoryPolicy? memoryPolicy = null)
        {
            EtwSession = new ControlledKernelEtwSession(throwOnStart);
            ProcessSnapshotRunner = new ControlledProcessSnapshotRunner();

            var registry = new DriverRegistry();
            var resolver = new DriverSymbolResolver(registry);
            var processSnapshotProvider = new StubProcessSnapshotProvider();
            var window = TimeSpan.FromMilliseconds(10);

            _latencySampler = new InterruptLatencySampler(_isrEvents);
            _dpcAggregator = new DpcAggregator(_dpcEvents, resolver, window);
            _isrAggregator = new IsrAggregator(_isrEvents, resolver, window);
            _interruptEventAggregator = new InterruptEventAggregator(_dpcEvents, _isrEvents, resolver);
            _hardFaultAggregator = new HardFaultAggregator(_hardFaultEvents, processSnapshotProvider, window);
            _softFaultAggregator = new SoftFaultAggregator(_softFaultEvents, processSnapshotProvider, window);

            Runtime = new LiveLatencySessionRuntime(
                EtwSession,
                ProcessSnapshotRunner,
                _latencySampler,
                _dpcAggregator,
                _isrAggregator,
                _interruptEventAggregator,
                _hardFaultAggregator,
                _softFaultAggregator,
                memoryPolicy
            );
        }

        public LiveLatencySessionRuntime Runtime { get; }

        public ControlledKernelEtwSession EtwSession { get; }

        public ControlledProcessSnapshotRunner ProcessSnapshotRunner { get; }

        public async ValueTask DisposeAsync()
        {
            await Runtime.DisposeAsync();
            _dpcEvents.Dispose();
            _isrEvents.Dispose();
            _hardFaultEvents.Dispose();
            _softFaultEvents.Dispose();
        }
    }

    private sealed class ControlledKernelEtwSession(bool throwOnStart) : IKernelEtwSessionController
    {
        private readonly TaskCompletionSource _startEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _allowStartCompletion = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public int StartCallCount { get; private set; }

        public int StopCallCount { get; private set; }

        public int DisposeCallCount { get; private set; }

        public Task StartEntered => _startEntered.Task;

        public void AllowStartCompletion() => _allowStartCompletion.TrySetResult();

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            StartCallCount++;
            _startEntered.TrySetResult();
            await _allowStartCompletion.Task.WaitAsync(cancellationToken);
            if (throwOnStart)
            {
                throw new InvalidOperationException("boom");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCallCount++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ControlledProcessSnapshotRunner : IProcessSnapshotRunner
    {
        private readonly TaskCompletionSource _runEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _runExited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int DisposeCallCount { get; private set; }

        public Task RunEntered => _runEntered.Task;

        public Task RunExited => _runExited.Task;

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            _runEntered.TrySetResult();

            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            finally
            {
                _runExited.TrySetResult();
            }
        }

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TrackingSessionMemoryPolicy : ISessionMemoryPolicy
    {
        public int EnterCallCount { get; private set; }

        public int DisposeCallCount { get; private set; }

        public IDisposable TryEnter()
        {
            EnterCallCount++;
            return new TrackingLease(this);
        }

        private sealed class TrackingLease(TrackingSessionMemoryPolicy owner) : IDisposable
        {
            private bool _disposed;

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                owner.DisposeCallCount++;
            }
        }
    }

    private sealed class StubProcessSnapshotProvider : IProcessSnapshotProvider
    {
        private readonly Subject<Unit> _updates = new();

        public Observable<Unit> SnapshotCompleted => _updates;

        public void CopyLatestSnapshotsTo(IDictionary<int, ProcessMemorySnapshot> target)
        {
            target.Clear();
        }
    }

    private sealed class TrackingInterruptLatencySampler : IInterruptLatencySampler
    {
        private readonly Subject<InterruptLatencySample> _samples = new();

        public int DisposeCallCount { get; private set; }

        public Observable<InterruptLatencySample> Samples => _samples;

        public void Dispose()
        {
            DisposeCallCount++;
            _samples.Dispose();
        }
    }

    private sealed class TrackingDpcAggregator(Exception? disposeException = null) : IDpcAggregator
    {
        private readonly Subject<IReadOnlyList<DpcSample>> _samples = new();

        public int DisposeCallCount { get; private set; }

        public Observable<IReadOnlyList<DpcSample>> Samples => _samples;

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            _samples.Dispose();
            return disposeException is null ? ValueTask.CompletedTask : ValueTask.FromException(disposeException);
        }
    }

    private sealed class TrackingIsrAggregator(Exception? disposeException = null) : IIsrAggregator
    {
        private readonly Subject<IReadOnlyList<IsrSample>> _samples = new();

        public int DisposeCallCount { get; private set; }

        public Observable<IReadOnlyList<IsrSample>> Samples => _samples;

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            _samples.Dispose();
            return disposeException is null ? ValueTask.CompletedTask : ValueTask.FromException(disposeException);
        }
    }

    private sealed class TrackingHardFaultAggregator(Exception? disposeException = null) : IHardFaultAggregator
    {
        private readonly Subject<IReadOnlyList<ProcessHardFaultSample>> _samples = new();

        public int DisposeCallCount { get; private set; }

        public Observable<IReadOnlyList<ProcessHardFaultSample>> Samples => _samples;

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            _samples.Dispose();
            return disposeException is null ? ValueTask.CompletedTask : ValueTask.FromException(disposeException);
        }
    }

    private sealed class TrackingSoftFaultAggregator(Exception? disposeException = null) : ISoftFaultAggregator
    {
        private readonly Subject<IReadOnlyList<ProcessSoftFaultSample>> _samples = new();

        public int DisposeCallCount { get; private set; }

        public Observable<IReadOnlyList<ProcessSoftFaultSample>> Samples => _samples;

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            _samples.Dispose();
            return disposeException is null ? ValueTask.CompletedTask : ValueTask.FromException(disposeException);
        }
    }

    private sealed class TrackingInterruptEventAggregator(Exception? disposeException = null)
        : IInterruptEventAggregator
    {
        private readonly Subject<InterruptEventSample> _samples = new();

        public int DisposeCallCount { get; private set; }

        public Observable<InterruptEventSample> Samples => _samples;

        public void Dispose()
        {
            DisposeCallCount++;
            _samples.Dispose();
            if (disposeException is not null)
            {
                throw disposeException;
            }
        }
    }
}
