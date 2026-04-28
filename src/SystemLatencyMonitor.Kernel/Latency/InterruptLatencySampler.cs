using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Kernel.Latency;

public sealed class InterruptLatencySampler : IInterruptLatencySampler
{
    private readonly Subject<InterruptLatencySample> _subject = new();
    private readonly IDisposable _subscription;

    // Safe: OnNext is always called from the single ETW processing thread.
    private double _runningPeak;

    public InterruptLatencySampler(Observable<RawIsrEvent> isrStream)
    {
        _subscription = isrStream.Subscribe(OnNext);
    }

    public Observable<InterruptLatencySample> Samples => _subject;

    private void OnNext(RawIsrEvent rawEvent)
    {
        var currentUs = rawEvent.DurationMicroseconds;
        if (currentUs > _runningPeak)
        {
            _runningPeak = currentUs;
        }

        _subject.OnNext(new InterruptLatencySample(currentUs, _runningPeak, rawEvent.TimestampQpc));
    }

    public void Dispose()
    {
        _subscription.Dispose();
        _subject.OnCompleted();
    }
}
