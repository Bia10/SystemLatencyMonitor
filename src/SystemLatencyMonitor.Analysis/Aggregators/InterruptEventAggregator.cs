using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Aggregators;

public sealed class InterruptEventAggregator : IInterruptEventAggregator
{
    private readonly Subject<InterruptEventSample> _subject = new();
    private readonly IDriverAddressResolver _resolver;
    private readonly IDisposable _dpcSubscription;
    private readonly IDisposable _isrSubscription;

    public InterruptEventAggregator(
        Observable<RawDpcEvent> dpcEvents,
        Observable<RawIsrEvent> isrEvents,
        IDriverAddressResolver resolver
    )
    {
        _resolver = resolver;
        _dpcSubscription = dpcEvents.Subscribe(this, static (e, self) => self.OnDpc(e));
        _isrSubscription = isrEvents.Subscribe(this, static (e, self) => self.OnIsr(e));
    }

    public Observable<InterruptEventSample> Samples => _subject;

    private void OnDpc(RawDpcEvent rawEvent) =>
        PublishEvent(
            InterruptEventKind.Dpc,
            rawEvent.RoutineAddress,
            rawEvent.CpuIndex,
            rawEvent.DurationMicroseconds,
            rawEvent.TimestampQpc
        );

    private void OnIsr(RawIsrEvent rawEvent) =>
        PublishEvent(
            InterruptEventKind.Isr,
            rawEvent.RoutineAddress,
            rawEvent.CpuIndex,
            rawEvent.DurationMicroseconds,
            rawEvent.TimestampQpc
        );

    private void PublishEvent(
        InterruptEventKind kind,
        ulong routineAddress,
        byte cpuIndex,
        double durationMicroseconds,
        long timestampQpc
    )
    {
        _subject.OnNext(
            new InterruptEventSample(
                kind,
                _resolver.Resolve(routineAddress),
                routineAddress,
                cpuIndex,
                durationMicroseconds,
                timestampQpc
            )
        );
    }

    public void Dispose()
    {
        _dpcSubscription.Dispose();
        _isrSubscription.Dispose();
        _subject.OnCompleted();
    }
}
