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
}
