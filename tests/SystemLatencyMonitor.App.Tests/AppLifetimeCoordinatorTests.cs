using Microsoft.Extensions.Logging.Abstractions;
using R3;
using SystemLatencyMonitor.App;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.App.Tests;

public sealed class AppLifetimeCoordinatorTests
{
    [Test]
    public async Task StartSessionAsync_WhenStartFails_ShowsFatalErrorAndRequestsShutdown()
    {
        var sessionService = new FakeLatencySessionService { StartException = new InvalidOperationException("boom") };
        Exception? fatalException = null;
        string? fatalMessage = null;
        var shutdownCode = -1;
        var coordinator = CreateCoordinator(
            sessionService,
            (message, ex) =>
            {
                fatalMessage = message;
                fatalException = ex;
            },
            action => action()
        );

        await coordinator.StartSessionAsync(code => shutdownCode = code);

        await Assert.That(sessionService.StartCallCount).IsEqualTo(1);
        await Assert.That(shutdownCode).IsEqualTo(1);
        await Assert.That(fatalMessage).IsEqualTo("SystemLatencyMonitor failed to start.");
        await Assert.That(fatalException).IsNotNull();
    }

    [Test]
    public async Task StartSessionAsync_WhenShutdownWasRequestedDuringStartup_DoesNotShowFatalError()
    {
        using var sessionService = new BlockingStartLatencySessionService(new InvalidOperationException("boom"));
        Exception? fatalException = null;
        string? fatalMessage = null;
        var shutdownCode = -1;
        var coordinator = CreateCoordinator(
            sessionService,
            (message, ex) =>
            {
                fatalMessage = message;
                fatalException = ex;
            },
            action => action()
        );

        var startTask = coordinator.StartSessionAsync(code => shutdownCode = code);
        await sessionService.StartEntered;

        var decision = coordinator.BeginMainWindowClosing();
        sessionService.ReleaseStart();
        await startTask;

        await Assert.That(decision.DetachClosingHandler).IsTrue();
        await Assert.That(fatalMessage).IsNull();
        await Assert.That(fatalException).IsNull();
        await Assert.That(shutdownCode).IsEqualTo(-1);
    }

    [Test]
    public async Task HandleDesktopExitAsync_BeforeSuccessfulStartup_DoesNotStopSession()
    {
        var sessionService = new FakeLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        await coordinator.HandleDesktopExitAsync();

        await Assert.That(sessionService.StopCallCount).IsEqualTo(0);
    }

    [Test]
    public async Task HandleDesktopExitAsync_BeforeSuccessfulStartup_DoesNotBlockLaterShutdown()
    {
        var sessionService = new FakeLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        await coordinator.HandleDesktopExitAsync();
        await coordinator.StartSessionAsync(_ => { });

        var decision = coordinator.BeginMainWindowClosing();

        await Assert.That(decision.Cancel).IsTrue();
        await Assert.That(decision.BeginShutdown).IsTrue();

        await coordinator.CompleteMainWindowClosingAsync();

        await Assert.That(sessionService.StopCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task HandleDesktopExitAsync_AfterSuccessfulStartup_StopsAtMostOnce()
    {
        var sessionService = new FakeLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        await coordinator.StartSessionAsync(_ => { });
        await coordinator.HandleDesktopExitAsync();
        await coordinator.HandleDesktopExitAsync();

        await Assert.That(sessionService.StartCallCount).IsEqualTo(1);
        await Assert.That(sessionService.StopCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task BeginMainWindowClosing_BeforeStartupCompleted_AllowsCloseAndDetachesHandler()
    {
        var sessionService = new FakeLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        var decision = coordinator.BeginMainWindowClosing();

        await Assert.That(decision.Cancel).IsFalse();
        await Assert.That(decision.DetachClosingHandler).IsTrue();
        await Assert.That(decision.BeginShutdown).IsFalse();
        await Assert.That(sessionService.StopCallCount).IsEqualTo(0);
    }

    [Test]
    public async Task BeginMainWindowClosing_AfterStartupCompleted_CancelsImmediatelyAndDefersShutdownWork()
    {
        var sessionService = new FakeLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        await coordinator.StartSessionAsync(_ => { });

        var decision = coordinator.BeginMainWindowClosing();

        await Assert.That(decision.Cancel).IsTrue();
        await Assert.That(decision.DetachClosingHandler).IsFalse();
        await Assert.That(decision.BeginShutdown).IsTrue();
        await Assert.That(sessionService.StopCallCount).IsEqualTo(0);

        await coordinator.CompleteMainWindowClosingAsync();

        await Assert.That(sessionService.StopCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task BeginMainWindowClosing_AfterShutdownRequest_CancelsSecondClickUntilRelease()
    {
        var sessionService = new FakeLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        await coordinator.StartSessionAsync(_ => { });
        _ = coordinator.BeginMainWindowClosing();

        var second = coordinator.BeginMainWindowClosing();

        await Assert.That(second.Cancel).IsTrue();
        await Assert.That(second.BeginShutdown).IsFalse();
        await Assert.That(sessionService.StopCallCount).IsEqualTo(0);

        await coordinator.CompleteMainWindowClosingAsync();

        var released = coordinator.BeginMainWindowClosing();

        await Assert.That(released.Cancel).IsFalse();
        await Assert.That(released.BeginShutdown).IsFalse();
        await Assert.That(sessionService.StopCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteMainWindowClosingAsync_WhenStopBlocksSynchronously_ReturnsTaskPromptly()
    {
        using var sessionService = new BlockingStopLatencySessionService();
        var coordinator = CreateCoordinator(sessionService);

        await coordinator.StartSessionAsync(_ => { });
        _ = coordinator.BeginMainWindowClosing();

        using var callerThreadReady = new ManualResetEventSlim();
        var returnedTaskSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callerThread = new Thread(() =>
        {
            callerThreadReady.Set();

            try
            {
                var task = coordinator.CompleteMainWindowClosingAsync();
                returnedTaskSource.SetResult(task);
            }
            catch (Exception ex)
            {
                returnedTaskSource.SetException(ex);
            }
        });

        callerThread.Start();
        callerThreadReady.Wait();

        var completed = await Task.WhenAny(returnedTaskSource.Task, Task.Delay(TimeSpan.FromSeconds(1)));

        await Assert.That(completed).IsSameReferenceAs(returnedTaskSource.Task);

        await sessionService.StopEntered;
        sessionService.ReleaseStop();
        await sessionService.StopCompleted;
        await await returnedTaskSource.Task;
        callerThread.Join();
        await Assert.That(sessionService.StopCallCount).IsEqualTo(1);
    }

    private static AppLifetimeCoordinator CreateCoordinator(
        FakeLatencySessionService sessionService,
        Action<string, Exception>? showFatalError = null,
        Action<Action>? postToUi = null
    ) => new(sessionService, NullLogger.Instance, showFatalError ?? ((string _, Exception _) => { }), postToUi);

    private class FakeLatencySessionService : SystemLatencyMonitor.Contracts.ILatencySessionService
    {
        private readonly Subject<SessionLatencySample> _sessionInterruptLatency = new();
        private readonly Subject<SessionInterruptEvent> _sessionInterruptEvents = new();
        private readonly Subject<IReadOnlyList<SessionProcessHardFaultSample>> _sessionHardFaults = new();
        private readonly Subject<IReadOnlyList<SessionProcessSoftFaultSample>> _sessionSoftFaults = new();
        private readonly Subject<SessionDiagnosis> _sessionDiagnosis = new();

        public Exception? StartException { get; set; }

        public int StartCallCount { get; protected set; }

        public int StopCallCount { get; private set; }

        public Observable<SessionLatencySample> InterruptLatency => _sessionInterruptLatency;

        public Observable<SessionInterruptEvent> InterruptEvents => _sessionInterruptEvents;

        public Observable<IReadOnlyList<SessionProcessHardFaultSample>> HardFaults => _sessionHardFaults;

        public Observable<IReadOnlyList<SessionProcessSoftFaultSample>> SoftFaults => _sessionSoftFaults;

        public Observable<SessionDiagnosis> Diagnosis => _sessionDiagnosis;

        public virtual Task StartAsync(CancellationToken cancellationToken = default)
        {
            StartCallCount++;
            if (StartException is not null)
            {
                throw StartException;
            }

            return Task.CompletedTask;
        }

        public virtual Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCallCount++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _sessionInterruptLatency.Dispose();
            _sessionInterruptEvents.Dispose();
            _sessionHardFaults.Dispose();
            _sessionSoftFaults.Dispose();
            _sessionDiagnosis.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BlockingStopLatencySessionService : FakeLatencySessionService, IDisposable
    {
        private readonly ManualResetEventSlim _releaseStop = new(false);
        private readonly TaskCompletionSource _stopEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _stopCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task StopEntered => _stopEntered.Task;

        public Task StopCompleted => _stopCompleted.Task;

        public override Task StopAsync(CancellationToken cancellationToken = default)
        {
            _stopEntered.TrySetResult();
            _releaseStop.Wait(cancellationToken);
            var result = base.StopAsync(cancellationToken);
            _stopCompleted.TrySetResult();
            return result;
        }

        public void ReleaseStop() => _releaseStop.Set();

        public void Dispose() => _releaseStop.Dispose();
    }

    private sealed class BlockingStartLatencySessionService(Exception startException)
        : FakeLatencySessionService,
            IDisposable
    {
        private readonly TaskCompletionSource _releaseStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _startEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task StartEntered => _startEntered.Task;

        public override async Task StartAsync(CancellationToken cancellationToken = default)
        {
            StartCallCount++;
            _startEntered.TrySetResult();
            await _releaseStart.Task.WaitAsync(cancellationToken);
            throw startException;
        }

        public void ReleaseStart() => _releaseStart.TrySetResult();

        public void Dispose() { }
    }
}
