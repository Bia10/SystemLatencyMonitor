namespace SystemLatencyMonitor.Kernel.Etw;

internal static class EtwOpcodes
{
    public const byte HardFault = 32;
    public const byte DpcStart = 66;
    public const byte IsrEnd = 67;
    public const byte DpcEnd = 68;
}
