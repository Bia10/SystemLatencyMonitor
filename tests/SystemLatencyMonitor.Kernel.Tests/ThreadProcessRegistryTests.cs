using SystemLatencyMonitor.Kernel.PageFaults;

namespace SystemLatencyMonitor.Kernel.Tests;

public sealed class ThreadProcessRegistryTests
{
    [Test]
    public async Task ReplaceFrom_RetainsRecentlySeenMappings()
    {
        var registry = new ThreadProcessRegistry();

        registry.ReplaceFrom(new Dictionary<uint, uint> { [10U] = 100U });
        registry.ReplaceFrom([]);

        var resolved = registry.TryResolveProcessId(10U, out var processId);

        await Assert.That(resolved).IsTrue();
        await Assert.That(processId).IsEqualTo(100U);
    }

    [Test]
    public async Task ReplaceFrom_UpdatesActiveThreadMappings()
    {
        var registry = new ThreadProcessRegistry();

        registry.ReplaceFrom(new Dictionary<uint, uint> { [10U] = 100U });
        registry.ReplaceFrom(new Dictionary<uint, uint> { [10U] = 200U });

        var resolved = registry.TryResolveProcessId(10U, out var processId);

        await Assert.That(resolved).IsTrue();
        await Assert.That(processId).IsEqualTo(200U);
    }

    [Test]
    public async Task ReplaceFrom_DropsStaleMappings()
    {
        var registry = new ThreadProcessRegistry();

        registry.ReplaceFrom(new Dictionary<uint, uint> { [10U] = 100U });
        for (var index = 0; index < 160; index++)
        {
            registry.ReplaceFrom([]);
        }

        var resolved = registry.TryResolveProcessId(10U, out _);

        await Assert.That(resolved).IsFalse();
    }
}
