using System.Reflection;
using System.Runtime.InteropServices;
using SystemLatencyMonitor.Kernel.Etw;

namespace SystemLatencyMonitor.Kernel.Tests;

public sealed class NativeEtwLayoutTests
{
    [Test]
    public async Task NativeEtw_RenamedLibraryImportsKeepNativeEntryPoints()
    {
        await AssertLibraryImportEntryPoint(nameof(GetProcessTraceCore), "ProcessTrace");
        await AssertLibraryImportEntryPoint(nameof(GetCloseTraceCore), "CloseTrace");
    }

    [Test]
    public async Task EventTraceLogFile_MatchesNativeLayoutForEtwCallbacks()
    {
        await Assert.That(Marshal.SizeOf<EventTrace>()).IsEqualTo(IntPtr.Size == 8 ? 88 : 84);
        await Assert.That(Marshal.SizeOf<TraceLogfileHeader>()).IsEqualTo(IntPtr.Size == 8 ? 280 : 264);
        var marshaledSize = Marshal.SizeOf<EventTraceLogFile>();
        await Assert
            .That(Marshal.OffsetOf<EventTraceLogFile>(nameof(EventTraceLogFile.EventCallback)).ToInt64())
            .IsEqualTo(IntPtr.Size == 8 ? 424L : 388L);
        var contextOffset = Marshal.OffsetOf<EventTraceLogFile>(nameof(EventTraceLogFile.Context)).ToInt64();

        await Assert.That(contextOffset).IsEqualTo(IntPtr.Size == 8 ? 440L : 396L);
        await Assert.That(marshaledSize).IsGreaterThanOrEqualTo((int)(contextOffset + IntPtr.Size));
    }

    private static async Task AssertLibraryImportEntryPoint(string accessorName, string expectedEntryPoint)
    {
        var method =
            typeof(NativeEtwLayoutTests)
                .GetMethod(accessorName, BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, null) as MethodInfo;

        await Assert.That(method).IsNotNull();
        await Assert
            .That(method!.GetCustomAttribute<LibraryImportAttribute>()?.EntryPoint)
            .IsEqualTo(expectedEntryPoint);
    }

    private static MethodInfo GetProcessTraceCore() =>
        typeof(NativeEtw).GetMethod("ProcessTraceCore", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static MethodInfo GetCloseTraceCore() =>
        typeof(NativeEtw).GetMethod("CloseTraceCore", BindingFlags.NonPublic | BindingFlags.Static)!;
}
