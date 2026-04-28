using SystemLatencyMonitor.Kernel.PageFaults;

namespace SystemLatencyMonitor.Kernel.Tests;

public sealed class SystemProcessInfoParserTests
{
    [Test]
    public async Task TryGetProcessName_WithNullBuffer_ReturnsFalseForUnknownPid()
    {
        var matched = SystemProcessInfoParser.TryGetProcessName(nint.Zero, 0, 999, out var processName);
        var name = processName.ToString();

        await Assert.That(matched).IsFalse();
        await Assert.That(name).IsEmpty();
    }

    [Test]
    public async Task TryGetProcessName_WithNullBuffer_ReturnsIdleForPidZero()
    {
        var matched = SystemProcessInfoParser.TryGetProcessName(nint.Zero, 0, 0, out var processName);
        var name = processName.ToString();

        await Assert.That(matched).IsTrue();
        await Assert.That(name).IsEqualTo("Idle");
    }

    [Test]
    public async Task TryGetProcessName_WithNullBuffer_ReturnsSystemForPidFour()
    {
        var matched = SystemProcessInfoParser.TryGetProcessName(nint.Zero, 0, 4, out var processName);
        var name = processName.ToString();

        await Assert.That(matched).IsTrue();
        await Assert.That(name).IsEqualTo("System");
    }

    [Test]
    public unsafe Task TryGetProcessName_WithValidBuffer_ReturnsBufferContents()
    {
        const string expected = "mydriver.sys";
        fixed (char* namePtr = expected)
        {
            var matched = SystemProcessInfoParser.TryGetProcessName(
                (nint)namePtr,
                (ushort)(expected.Length * sizeof(char)),
                999,
                out var processName
            );
            var name = processName.ToString();

            // Synchronous assertions inside unsafe/fixed block - cannot cross await boundary here
            if (!matched)
                throw new Exception("TryGetProcessName returned false");
            if (name != expected)
                throw new Exception($"Expected '{expected}' but got '{name}'");
        }

        return Task.CompletedTask;
    }

    [Test]
    public async Task TryGetProcessName_WithNegativePid_ReturnsFalse()
    {
        var matched = SystemProcessInfoParser.TryGetProcessName(nint.Zero, 0, -1, out var name);
        var nameStr = name.ToString();

        await Assert.That(matched).IsFalse();
        await Assert.That(nameStr).IsEmpty();
    }
}
