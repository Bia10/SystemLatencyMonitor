using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Etw;
using SystemLatencyMonitor.Kernel.Latency;
using SystemLatencyMonitor.Kernel.PageFaults;

namespace SystemLatencyMonitor.App.Services;

internal sealed class LiveLatencySessionRuntime : ILatencySessionRuntime
{
    private readonly IKernelEtwSessionController _etwSession;
    private readonly IProcessSnapshotRunner _processSnapshotCollector;
    private readonly IInterruptLatencySampler _latencySampler;
    private readonly IDpcAggregator _dpcAggregator;
    private readonly IIsrAggregator _isrAggregator;
    private readonly IInterruptEventAggregator _interruptEventAggregator;
    private readonly IHardFaultAggregator _hardFaultAggregator;
    private readonly ISoftFaultAggregator _softFaultAggregator;
    private readonly ISessionMemoryPolicy _memoryPolicy;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

    private ActiveRun? _activeRun;
    private bool _disposed;

    public LiveLatencySessionRuntime(
        IKernelEtwSessionController etwSession,
        IProcessSnapshotRunner processSnapshotCollector,
        IInterruptLatencySampler latencySampler,
        IDpcAggregator dpcAggregator,
        IIsrAggregator isrAggregator,
        IInterruptEventAggregator interruptEventAggregator,
        IHardFaultAggregator hardFaultAggregator,
        ISoftFaultAggregator softFaultAggregator,
        ISessionMemoryPolicy? memoryPolicy = null
    )
    {
        _etwSession = etwSession;
        _processSnapshotCollector = processSnapshotCollector;
        _latencySampler = latencySampler;
        _dpcAggregator = dpcAggregator;
        _isrAggregator = isrAggregator;
        _interruptEventAggregator = interruptEventAggregator;
        _hardFaultAggregator = hardFaultAggregator;
        _softFaultAggregator = softFaultAggregator;
        _memoryPolicy = memoryPolicy ?? new NoGcSessionMemoryPolicy();

        InterruptLatency = _latencySampler.Samples;
        DpcSamples = _dpcAggregator.Samples;
        IsrSamples = _isrAggregator.Samples;
        InterruptEvents = _interruptEventAggregator.Samples;
        HardFaults = _hardFaultAggregator.Samples;
        SoftFaults = _softFaultAggregator.Samples;
    }

    public Observable<InterruptLatencySample> InterruptLatency { get; }

    public Observable<IReadOnlyList<DpcSample>> DpcSamples { get; }

    public Observable<IReadOnlyList<IsrSample>> IsrSamples { get; }

    public Observable<InterruptEventSample> InterruptEvents { get; }

    public Observable<IReadOnlyList<ProcessHardFaultSample>> HardFaults { get; }

    public Observable<IReadOnlyList<ProcessSoftFaultSample>> SoftFaults { get; }

    public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(LiveLatencySessionRuntime));
            }

            if (_activeRun is not null)
            {
                return false;
            }

            var runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var memoryLease = _memoryPolicy.TryEnter();
            var runToken = runCts.Token;
            Task? processSnapshotTask = null;

            try
            {
                processSnapshotTask = _processSnapshotCollector.RunAsync(runToken);
                await _etwSession.StartAsync(runToken).ConfigureAwait(false);
                _activeRun = new ActiveRun(runCts, processSnapshotTask, memoryLease);
            }
            catch
            {
                runCts.Cancel();
                if (processSnapshotTask is not null)
                {
                    await AwaitCanceledBackgroundTaskAsync(processSnapshotTask).ConfigureAwait(false);
                }

                memoryLease.Dispose();
                runCts.Dispose();
                throw;
            }

            return true;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var activeRun = _activeRun;
            if (activeRun is null)
            {
                return;
            }

            _activeRun = null;
            activeRun.CancellationSource.Cancel();

            try
            {
                await Task.WhenAll(_etwSession.StopAsync(cancellationToken), activeRun.ProcessSnapshotTask)
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            finally
            {
                activeRun.MemoryLease.Dispose();
                activeRun.CancellationSource.Dispose();
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private static async Task AwaitCanceledBackgroundTaskAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }
        finally
        {
            _lifecycleGate.Release();
        }

        await StopAsync().ConfigureAwait(false);
        _interruptEventAggregator.Dispose();
        await _isrAggregator.DisposeAsync().ConfigureAwait(false);
        await _dpcAggregator.DisposeAsync().ConfigureAwait(false);
        await _hardFaultAggregator.DisposeAsync().ConfigureAwait(false);
        await _softFaultAggregator.DisposeAsync().ConfigureAwait(false);
        _latencySampler.Dispose();
        await _processSnapshotCollector.DisposeAsync().ConfigureAwait(false);
        await _etwSession.DisposeAsync().ConfigureAwait(false);
    }

    private sealed class ActiveRun(
        CancellationTokenSource cancellationSource,
        Task processSnapshotTask,
        IDisposable memoryLease
    )
    {
        public CancellationTokenSource CancellationSource { get; } = cancellationSource;

        public Task ProcessSnapshotTask { get; } = processSnapshotTask;

        public IDisposable MemoryLease { get; } = memoryLease;
    }
}
