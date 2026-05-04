using System.Buffers;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class PooledTrendBarsTests
{
    [Test]
    public async Task Dispose_ReturnsBufferToPoolOnce()
    {
        var pool = new TrackingTrendBarPool();
        var bars = new PooledTrendBars(4, pool);
        bars[0] = new TrendBarViewModel(TrendBarFill.Low, 0.5D, false);

        bars.Dispose();
        bars.Dispose();

        await Assert.That(pool.ReturnCallCount).IsEqualTo(1);
    }

    private sealed class TrackingTrendBarPool : ArrayPool<TrendBarViewModel>
    {
        private readonly TrendBarViewModel[] _buffer = new TrendBarViewModel[4];

        public int ReturnCallCount { get; private set; }

        public override TrendBarViewModel[] Rent(int minimumLength) => _buffer;

        public override void Return(TrendBarViewModel[] array, bool clearArray = false)
        {
            ReturnCallCount++;
        }
    }
}
