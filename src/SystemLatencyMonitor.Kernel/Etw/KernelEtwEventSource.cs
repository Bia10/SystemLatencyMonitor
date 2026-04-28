using R3;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.Kernel.Etw;

internal sealed class KernelEtwEventSource
{
    private readonly Subject<RawDpcEvent> _dpcSubject = new();
    private readonly Subject<RawIsrEvent> _isrSubject = new();
    private readonly Subject<RawHardFaultEvent> _hardFaultSubject = new();
    private readonly Subject<RawSoftPageFaultEvent> _softPageFaultSubject = new();

    public Observable<RawDpcEvent> DpcEvents => _dpcSubject;

    public Observable<RawIsrEvent> IsrEvents => _isrSubject;

    public Observable<RawHardFaultEvent> HardFaultEvents => _hardFaultSubject;

    public Observable<RawSoftPageFaultEvent> SoftPageFaultEvents => _softPageFaultSubject;

    public void Publish(RawDpcEvent dpcEvent) => _dpcSubject.OnNext(dpcEvent);

    public void Publish(RawIsrEvent isrEvent) => _isrSubject.OnNext(isrEvent);

    public void Publish(RawHardFaultEvent hardFaultEvent) => _hardFaultSubject.OnNext(hardFaultEvent);

    public void Publish(RawSoftPageFaultEvent softPageFaultEvent) => _softPageFaultSubject.OnNext(softPageFaultEvent);

    public void Complete()
    {
        _dpcSubject.OnCompleted();
        _isrSubject.OnCompleted();
        _hardFaultSubject.OnCompleted();
        _softPageFaultSubject.OnCompleted();
    }
}
