using SystemLatencyMonitor.Kernel.SystemInfo;

namespace SystemLatencyMonitor.Kernel.Tests;

public sealed class SystemInfoReaderTests
{
    [Test]
    public async Task Read_ReturnsBasicMachineInformation()
    {
        var info = SystemInfoReader.Read();

        await Assert.That(string.IsNullOrWhiteSpace(info.CpuName)).IsFalse();
        await Assert.That(info.LogicalCores).IsGreaterThan(0);
        await Assert.That(info.TotalRamBytes).IsGreaterThan(0UL);
    }
}
