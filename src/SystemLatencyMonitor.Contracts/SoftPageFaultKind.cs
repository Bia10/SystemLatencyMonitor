namespace SystemLatencyMonitor.Contracts;

public enum SoftPageFaultKind
{
    TransitionFault,
    DemandZeroFault,
    CopyOnWrite,
    GuardPageFault,
}
