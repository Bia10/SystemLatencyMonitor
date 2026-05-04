using System.Runtime.ExceptionServices;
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
    private Task? _disposeTask;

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

            using var startupCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var runCts = new CancellationTokenSource();
            var runToken = runCts.Token;
            Task? processSnapshotTask = null;
            IDisposable? memoryLease = null;

            try
            {
                processSnapshotTask = _processSnapshotCollector.RunAsync(runToken);
                using var startupRegistration = runToken.Register(
                    static state => ((CancellationTokenSource)state!).Cancel(),
                    startupCts
                );
                await _etwSession.StartAsync(startupCts.Token).ConfigureAwait(false);
                memoryLease = _memoryPolicy.TryEnter();
                _activeRun = new ActiveRun(runCts, processSnapshotTask, memoryLease);
            }
            catch
            {
                runCts.Cancel();
                if (processSnapshotTask is not null)
                {
                    await AwaitCanceledBackgroundTaskAsync(processSnapshotTask).ConfigureAwait(false);
                }

                memoryLease?.Dispose();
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

    private static void AddDisposeException(ref List<Exception>? exceptions, Exception ex)
    {
        (exceptions ??= []).Add(ex);
    }

    public ValueTask DisposeAsync()
    {
        var disposeTask = Volatile.Read(ref _disposeTask);
        if (disposeTask is not null)
        {
            return new ValueTask(disposeTask);
        }

        var newDisposeTask = DisposeCoreAsync();
        var existingDisposeTask = Interlocked.CompareExchange(ref _disposeTask, newDisposeTask, null);
        return new ValueTask(existingDisposeTask ?? newDisposeTask);
    }

    private async Task DisposeCoreAsync()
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

        try
        {
            await StopAsync().ConfigureAwait(false);

            List<Exception>? exceptions = null;

            try
            {
                _interruptEventAggregator.Dispose();
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                await _isrAggregator.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                await _dpcAggregator.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                await _hardFaultAggregator.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                await _softFaultAggregator.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                _latencySampler.Dispose();
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                await _processSnapshotCollector.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
            }

            try
            {
                await _etwSession.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddDisposeException(ref exceptions, ex);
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
        finally
        {
            _lifecycleGate.Dispose();
        }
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
