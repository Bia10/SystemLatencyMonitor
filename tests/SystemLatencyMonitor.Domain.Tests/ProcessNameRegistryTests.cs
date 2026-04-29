using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Domain.Tests;

public sealed class ProcessNameRegistryTests
{
    [Test]
    public async Task Register_DeduplicatesMatchingNames()
    {
        var registry = new ProcessNameRegistry();

        var first = registry.Register("game.exe".AsSpan());
        var second = registry.Register("game.exe".AsSpan());

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(registry.GetNameString(first)).IsEqualTo("game.exe");
    }

    [Test]
    public async Task Register_WhenCapacityExceeded_DoesNotAliasFirstEntry()
    {
        var registry = new ProcessNameRegistry();

        for (var index = 0; index < 1024; index++)
        {
            _ = registry.Register($"process{index}".AsSpan());
        }

        var overflow = registry.Register("overflow".AsSpan());

        await Assert.That(overflow).IsEqualTo(ProcessNameRegistry.OverflowIndex);
        await Assert.That(registry.GetNameString(0)).IsEqualTo("process0");
        await Assert.That(registry.GetNameString(overflow)).IsEqualTo("process-overflow");
    }
}
