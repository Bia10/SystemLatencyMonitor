namespace SystemLatencyMonitor.Domain;

public interface IDriverRegistry
{
    DriverInfo GetInfo(int index);
}
