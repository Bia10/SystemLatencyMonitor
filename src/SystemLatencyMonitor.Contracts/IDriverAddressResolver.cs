namespace SystemLatencyMonitor.Contracts;

public interface IDriverAddressResolver
{
    int Resolve(ulong address);
}
