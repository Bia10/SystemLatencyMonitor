using SystemLatencyMonitor.App;

namespace SystemLatencyMonitor.App.Tests;

public sealed class AsyncDisposeTimeoutTests
{
    [Test]
    public async Task DisposeAsync_ReturnsTrueWhenDisposeCompletesWithinTimeout()
    {
        var disposable = new FakeAsyncDisposable(Task.CompletedTask);

        var disposed = await AsyncDisposeTimeout.DisposeAsync(disposable, TimeSpan.FromSeconds(1));

        await Assert.That(disposed).IsTrue();
        await Assert.That(disposable.DisposeCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task DisposeAsync_ReturnsFalseWhenDisposeTimesOut()
    {
        var blocker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposable = new FakeAsyncDisposable(blocker.Task);

        var disposed = await AsyncDisposeTimeout.DisposeAsync(disposable, TimeSpan.FromMilliseconds(20));

        await Assert.That(disposed).IsFalse();
        await Assert.That(disposable.DisposeCallCount).IsEqualTo(1);
        blocker.SetResult();
    }

    [Test]
    public async Task DisposeAsync_ReturnsFalseWhenDisposeThrows()
    {
        var disposable = new ThrowingAsyncDisposable();

        var disposed = await AsyncDisposeTimeout.DisposeAsync(disposable, TimeSpan.FromSeconds(1));

        await Assert.That(disposed).IsFalse();
        await Assert.That(disposable.DisposeCallCount).IsEqualTo(1);
    }

    private sealed class FakeAsyncDisposable(Task disposeTask) : IAsyncDisposable
    {
        public int DisposeCallCount { get; private set; }

        public async ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            await disposeTask.ConfigureAwait(false);
        }
    }

    private sealed class ThrowingAsyncDisposable : IAsyncDisposable
    {
        public int DisposeCallCount { get; private set; }

        public ValueTask DisposeAsync()
        {
            DisposeCallCount++;
            return ValueTask.FromException(new InvalidOperationException("boom"));
        }
    }
}
