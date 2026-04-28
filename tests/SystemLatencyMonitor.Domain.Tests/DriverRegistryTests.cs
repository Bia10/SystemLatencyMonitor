using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Domain.Tests;

public sealed class DriverRegistryTests
{
    [Test]
    public async Task Register_DeduplicatesMatchingNames()
    {
        var registry = new DriverRegistry();

        var first = registry.Register("ndis.sys".AsSpan());
        var second = registry.Register("ndis.sys".AsSpan());

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(registry.GetNameString(first)).IsEqualTo("ndis.sys");
    }

    [Test]
    public async Task Register_MergesRicherDriverMetadataIntoExistingEntry()
    {
        var registry = new DriverRegistry();

        var first = registry.Register("ndis.sys".AsSpan());
        var second = registry.Register(
            new DriverInfo(
                "ndis.sys",
                @"C:\Windows\System32\drivers\ndis.sys",
                "Microsoft Corporation",
                "10.0.26100.1",
                "NDIS System Driver",
                0xFFFFF80400000000UL,
                0x0010_0000UL
            )
        );

        var info = registry.GetInfo(first);

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(info.FileName).IsEqualTo("ndis.sys");
        await Assert.That(info.FullPath).IsEqualTo(@"C:\Windows\System32\drivers\ndis.sys");
        await Assert.That(info.CompanyName).IsEqualTo("Microsoft Corporation");
        await Assert.That(info.ProductVersion).IsEqualTo("10.0.26100.1");
        await Assert.That(info.FileDescription).IsEqualTo("NDIS System Driver");
        await Assert.That(info.BaseAddress).IsEqualTo(0xFFFFF80400000000UL);
        await Assert.That(info.ImageSize).IsEqualTo(0x0010_0000UL);
    }

    [Test]
    public async Task Register_MergesByFullPathWhenFileNameLookupMisses()
    {
        var registry = new DriverRegistry();

        var first = registry.Register(
            new DriverInfo(
                "placeholder.sys",
                @"C:\Windows\System32\drivers\ndis.sys",
                string.Empty,
                string.Empty,
                string.Empty,
                0UL,
                0UL
            )
        );
        var second = registry.Register(
            new DriverInfo(
                "ndis.sys",
                @"C:\Windows\System32\drivers\ndis.sys",
                "Microsoft Corporation",
                "10.0.26100.1",
                "NDIS System Driver",
                0xFFFFF80400000000UL,
                0x0010_0000UL
            )
        );

        var info = registry.GetInfo(first);

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(info.FileName).IsEqualTo("ndis.sys");
        await Assert.That(info.CompanyName).IsEqualTo("Microsoft Corporation");
        await Assert.That(info.FileDescription).IsEqualTo("NDIS System Driver");
    }

    [Test]
    public async Task Register_WhenCapacityExceeded_DoesNotAliasFirstEntry()
    {
        var registry = new DriverRegistry();

        for (var index = 0; index < DriverRegistry.MaxDrivers; index++)
        {
            _ = registry.Register($"driver{index}.sys".AsSpan());
        }

        var overflow = registry.Register("overflow.sys".AsSpan());

        await Assert.That(overflow).IsEqualTo(DriverRegistry.OverflowIndex);
        await Assert.That(registry.GetNameString(0)).IsEqualTo("driver0.sys");
        await Assert.That(registry.GetNameString(overflow)).IsEqualTo("driver-overflow");
        await Assert.That(registry.GetInfo(overflow)).IsEqualTo(DriverInfo.Overflow);
    }
}
