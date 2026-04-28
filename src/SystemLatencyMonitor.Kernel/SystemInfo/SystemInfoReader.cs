using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SystemLatencyMonitor.Kernel.SystemInfo;

public sealed record SystemInfo(
    string CpuName,
    int ReportedMhz,
    int LogicalCores,
    ulong TotalRamBytes,
    string BiosVendor,
    string BiosVersion
);

public static partial class SystemInfoReader
{
    public static SystemInfo Read()
    {
        using var cpuKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        using var biosKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");

        var cpuName = cpuKey?.GetValue("ProcessorNameString") as string ?? "Unknown CPU";
        var mhz = (int)(cpuKey?.GetValue("~MHz") ?? 0);
        var biosVendor = biosKey?.GetValue("BIOSVendor") as string ?? string.Empty;
        var biosVersion = biosKey?.GetValue("BIOSVersion") as string ?? string.Empty;
        var logicalCores = Environment.ProcessorCount;

        var memory = new MemoryStatusEx();
        memory.Length = (uint)Marshal.SizeOf<MemoryStatusEx>();
        _ = GlobalMemoryStatusEx(ref memory);

        return new SystemInfo(cpuName, mhz, logicalCores, memory.TotalPhys, biosVendor, biosVersion);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }
}
