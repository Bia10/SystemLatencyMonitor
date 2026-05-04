using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Kernel.Etw;
using SystemLatencyMonitor.Kernel.PageFaults;

namespace SystemLatencyMonitor.Kernel.Tests;

// NOTE: Decoder tests call KernelEtwEventDecoder directly. KernelEtwSession is tested only for
// the startup-handshake helpers (VerifyProcessingLoopStartedAsync) that are not purely decode logic.

public sealed class KernelEtwSessionTests
{
    private const long TestQpcFrequency = 100_000L;

    [Test]
    public async Task InitializeStartProperties_EnablesFileNameResolutionFlagsForHardFaults()
    {
        var method = typeof(KernelEtwSession).GetMethod(
            "InitializeStartProperties",
            BindingFlags.NonPublic | BindingFlags.Static
        );

        await Assert.That(method).IsNotNull();

        object[] args = [default(EventTraceProperties), (uint)4096];
        method!.Invoke(null, args);

        var properties = (EventTraceProperties)args[0];
        await Assert.That((properties.EnableFlags & (uint)KernelKeywords.DiskIO) != 0).IsTrue();
        await Assert.That((properties.EnableFlags & (uint)KernelKeywords.DiskFileIO) != 0).IsTrue();
        await Assert.That((properties.EnableFlags & (uint)KernelKeywords.FileIO) != 0).IsTrue();
        await Assert.That((properties.EnableFlags & (uint)KernelKeywords.FileIOInit) != 0).IsTrue();
    }

    [Test]
    public async Task TryReadHardFaultPayload_ReadsExpectedFields()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 1_000UL,
            readOffset: 4096UL,
            virtualAddress: 0xABCDEF0123456789UL,
            fileObjectKey: 0x1122334455667788UL,
            faultingThreadId: 222U,
            byteCount: 16384U
        );

        var matched = KernelEtwEventDecoder.TryReadHardFaultPayload(
            payload,
            1_312L,
            TestQpcFrequency,
            out var elapsedMilliseconds,
            out var readOffset,
            out var virtualAddress,
            out var fileObjectKey,
            out var faultingThreadId,
            out var byteCount
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(elapsedMilliseconds).IsEqualTo(3.12D);
        await Assert.That(readOffset).IsEqualTo(4096UL);
        await Assert.That(virtualAddress).IsEqualTo(0xABCDEF0123456789UL);
        await Assert.That(fileObjectKey).IsEqualTo(0x1122334455667788UL);
        await Assert.That(faultingThreadId).IsEqualTo(222U);
        await Assert.That(byteCount).IsEqualTo(16384U);
    }

    [Test]
    public async Task TryReadHardFaultPayload_UsesSuppliedTraceFrequencyForElapsedDuration()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 1_000_000UL,
            readOffset: 4096UL,
            virtualAddress: 0x1234UL,
            fileObjectKey: 0x5678UL,
            faultingThreadId: 222U,
            byteCount: 4096U
        );

        var matched = KernelEtwEventDecoder.TryReadHardFaultPayload(
            payload,
            4_000_000L,
            3_000_000_000L,
            out var elapsedMilliseconds,
            out _,
            out _,
            out _,
            out _,
            out _
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(elapsedMilliseconds).IsEqualTo(1D);
    }

    [Test]
    public async Task TryReadSoftPageFaultPayload_ReadsExpectedFields()
    {
        Span<byte> payload = stackalloc byte[IntPtr.Size * 2];
        WriteSoftPageFaultPayload(payload, virtualAddress: 0xABCDEF0123456789UL, programCounter: 0x1122334455667788UL);

        var matched = KernelEtwEventDecoder.TryReadSoftPageFaultPayload(
            payload,
            out var virtualAddress,
            out var programCounter
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(virtualAddress).IsEqualTo(0xABCDEF0123456789UL);
        await Assert.That(programCounter).IsEqualTo(0x1122334455667788UL);
    }

    [Test]
    public async Task TryReadFileObjectNamePayload_ReadsExpectedFields()
    {
        const string expectedFileName = "\\Windows\\System32\\ntdll.dll";
        Span<byte> payload = stackalloc byte[IntPtr.Size + ((expectedFileName.Length + 1) * sizeof(char))];
        WriteFileObjectNamePayload(payload, 0x12345678UL, expectedFileName);

        var matched = KernelEtwEventDecoder.TryReadFileObjectNamePayload(
            payload,
            out var fileObjectKey,
            out var fileName
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(fileObjectKey).IsEqualTo(0x12345678UL);
        await Assert.That(fileName).IsEqualTo(expectedFileName);
    }

    [Test]
    public async Task TryReadPerfInfoPayload_ReadsRoutineAddressAndElapsedTicks()
    {
        Span<byte> payload = stackalloc byte[16];
        BitConverter.TryWriteBytes(payload, 100UL);
        BitConverter.TryWriteBytes(payload[8..], 0x1122334455667788UL);

        var matched = KernelEtwEventDecoder.TryReadPerfInfoPayload(
            payload,
            140L,
            out var routineAddress,
            out var elapsedQpcTicks
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(routineAddress).IsEqualTo(0x1122334455667788UL);
        await Assert.That(elapsedQpcTicks).IsEqualTo(40U);
    }

    [Test]
    public async Task TimestampTicksToMicroseconds_UsesSuppliedTraceFrequency()
    {
        var microseconds = KernelEtwEventDecoder.TimestampTicksToMicroseconds(3_000L, 3_000_000_000L);

        await Assert.That(microseconds).IsEqualTo(1D);
    }

    [Test]
    public async Task TimestampTicksToMilliseconds_UsesSuppliedTraceFrequency()
    {
        var milliseconds = KernelEtwEventDecoder.TimestampTicksToMilliseconds(3_000_000L, 3_000_000_000L);

        await Assert.That(milliseconds).IsEqualTo(1D);
    }

    [Test]
    public async Task TryCalculateElapsedQpcTicks_RejectsBackwardsTimestamps()
    {
        var matched = KernelEtwEventDecoder.TryCalculateElapsedQpcTicks(99L, 100UL, out var elapsedQpcTicks);

        await Assert.That(matched).IsFalse();
        await Assert.That(elapsedQpcTicks).IsEqualTo(0U);
    }

    [Test]
    public async Task TryCalculateElapsedQpcTicks_RejectsOverflowedDurations()
    {
        var matched = KernelEtwEventDecoder.TryCalculateElapsedQpcTicks(
            (long)uint.MaxValue + 100L,
            0UL,
            out var elapsedQpcTicks
        );

        await Assert.That(matched).IsFalse();
        await Assert.That(elapsedQpcTicks).IsEqualTo(0U);
    }

    [Test]
    public async Task TryCreatePerfInfoEvent_MapsDpcOpcodesToDpcEvents()
    {
        foreach (var opcode in new byte[] { 66, 68 })
        {
            var matched = KernelEtwEventDecoder.TryCreatePerfInfoEvent(
                KernelProviderGuids.PerfInfo,
                opcode,
                0x1234UL,
                25U,
                2.5D,
                2,
                42L,
                out var kind,
                out var dpc,
                out var isr
            );

            await Assert.That(matched).IsTrue();
            await Assert.That(kind).IsEqualTo(PerfInfoEventKind.Dpc);
            await Assert.That(dpc.RoutineAddress).IsEqualTo(0x1234UL);
            await Assert.That(dpc.ElapsedQpcTicks).IsEqualTo(25U);
            await Assert.That(dpc.DurationMicroseconds).IsEqualTo(2.5D);
            await Assert.That(isr).IsEqualTo(default(RawIsrEvent));
        }
    }

    [Test]
    public async Task TryCreatePerfInfoEvent_MapsIsrOpcodeToIsrEvent()
    {
        var matched = KernelEtwEventDecoder.TryCreatePerfInfoEvent(
            KernelProviderGuids.PerfInfo,
            67,
            0x5678UL,
            10U,
            1.25D,
            1,
            99L,
            out var kind,
            out var dpc,
            out var isr
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(kind).IsEqualTo(PerfInfoEventKind.Isr);
        await Assert.That(isr.RoutineAddress).IsEqualTo(0x5678UL);
        await Assert.That(isr.ElapsedQpcTicks).IsEqualTo(10U);
        await Assert.That(isr.DurationMicroseconds).IsEqualTo(1.25D);
        await Assert.That(dpc).IsEqualTo(default(RawDpcEvent));
    }

    [Test]
    public async Task TryCreatePerfInfoEvent_IgnoresNonPerfInfoProviders()
    {
        var matched = KernelEtwEventDecoder.TryCreatePerfInfoEvent(
            Guid.Empty,
            68,
            1UL,
            2U,
            0.2D,
            3,
            4L,
            out var kind,
            out var dpc,
            out var isr
        );

        await Assert.That(matched).IsFalse();
        await Assert.That(kind).IsEqualTo(PerfInfoEventKind.None);
        await Assert.That(dpc).IsEqualTo(default(RawDpcEvent));
        await Assert.That(isr).IsEqualTo(default(RawIsrEvent));
    }

    [Test]
    public async Task TryCreateHardFaultEvent_MapsHardFaultOpcodeToHardFaultEvent()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 1_000UL,
            readOffset: 8192UL,
            virtualAddress: 0x12345678UL,
            fileObjectKey: 0x22334455UL,
            faultingThreadId: 200U,
            byteCount: 4096U
        );

        var matched = KernelEtwEventDecoder.TryCreateHardFaultEvent(
            KernelProviderGuids.PageFault,
            EtwOpcodes.HardFault,
            100U,
            uint.MaxValue,
            payload,
            1_275L,
            TestQpcFrequency,
            static _ => uint.MaxValue,
            out var hardFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(hardFaultEvent.ProcessId).IsEqualTo(100U);
        await Assert.That(hardFaultEvent.ThreadId).IsEqualTo(200U);
        await Assert.That(hardFaultEvent.ElapsedMilliseconds).IsEqualTo(2.75D);
        await Assert.That(hardFaultEvent.ReadOffset).IsEqualTo(8192UL);
        await Assert.That(hardFaultEvent.VirtualAddress).IsEqualTo(0x12345678UL);
        await Assert.That(hardFaultEvent.FileObjectKey).IsEqualTo(0x22334455UL);
        await Assert.That(hardFaultEvent.ByteCount).IsEqualTo(4096U);
        await Assert.That(hardFaultEvent.TimestampQpc).IsEqualTo(1_275L);
    }

    [Test]
    public async Task TryCreateHardFaultEvent_IgnoresNonHardFaultOpcodes()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 1_000UL,
            readOffset: 8192UL,
            virtualAddress: 0x12345678UL,
            fileObjectKey: 0x22334455UL,
            faultingThreadId: 200U,
            byteCount: 4096U
        );

        var matched = KernelEtwEventDecoder.TryCreateHardFaultEvent(
            KernelProviderGuids.PageFault,
            31,
            100U,
            uint.MaxValue,
            payload,
            1_275L,
            TestQpcFrequency,
            static _ => uint.MaxValue,
            out var hardFaultEvent
        );

        await Assert.That(matched).IsFalse();
        await Assert.That(hardFaultEvent).IsEqualTo(default(RawHardFaultEvent));
    }

    [Test]
    public async Task TryCreateHardFaultEvent_ResolvesProcessIdFromThreadWhenHeaderPidIsInvalid()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 2_000UL,
            readOffset: 4096UL,
            virtualAddress: 0x1234UL,
            fileObjectKey: 0x5678UL,
            faultingThreadId: 200U,
            byteCount: 2048U
        );

        var matched = KernelEtwEventDecoder.TryCreateHardFaultEvent(
            KernelProviderGuids.PageFault,
            EtwOpcodes.HardFault,
            uint.MaxValue,
            uint.MaxValue,
            payload,
            2_150L,
            TestQpcFrequency,
            static threadId => threadId == 200U ? 100U : uint.MaxValue,
            out var hardFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(hardFaultEvent.ProcessId).IsEqualTo(100U);
        await Assert.That(hardFaultEvent.ThreadId).IsEqualTo(200U);
        await Assert.That(hardFaultEvent.ElapsedMilliseconds).IsEqualTo(1.5D);
        await Assert.That(hardFaultEvent.ByteCount).IsEqualTo(2048U);
    }

    [Test]
    public async Task TryCreateHardFaultEvent_PrefersFaultingThreadOwnershipOverHeaderPid()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 2_000UL,
            readOffset: 4096UL,
            virtualAddress: 0x1234UL,
            fileObjectKey: 0x5678UL,
            faultingThreadId: 200U,
            byteCount: 2048U
        );

        var matched = KernelEtwEventDecoder.TryCreateHardFaultEvent(
            KernelProviderGuids.PageFault,
            EtwOpcodes.HardFault,
            4U,
            uint.MaxValue,
            payload,
            2_150L,
            TestQpcFrequency,
            static threadId => threadId == 200U ? 100U : uint.MaxValue,
            out var hardFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(hardFaultEvent.ProcessId).IsEqualTo(100U);
        await Assert.That(hardFaultEvent.ThreadId).IsEqualTo(200U);
        await Assert.That(hardFaultEvent.ElapsedMilliseconds).IsEqualTo(1.5D);
        await Assert.That(hardFaultEvent.ByteCount).IsEqualTo(2048U);
    }

    [Test]
    public async Task TryCreateHardFaultEvent_FallsBackToSystemWhenThreadResolutionFails()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 2_000UL,
            readOffset: 4096UL,
            virtualAddress: 0x1234UL,
            fileObjectKey: 0x5678UL,
            faultingThreadId: 200U,
            byteCount: 2048U
        );

        var matched = KernelEtwEventDecoder.TryCreateHardFaultEvent(
            KernelProviderGuids.PageFault,
            EtwOpcodes.HardFault,
            uint.MaxValue,
            uint.MaxValue,
            payload,
            2_150L,
            TestQpcFrequency,
            static _ => uint.MaxValue,
            out var hardFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(hardFaultEvent.ProcessId).IsEqualTo(4U);
        await Assert.That(hardFaultEvent.ThreadId).IsEqualTo(200U);
        await Assert.That(hardFaultEvent.ElapsedMilliseconds).IsEqualTo(1.5D);
        await Assert.That(hardFaultEvent.ByteCount).IsEqualTo(2048U);
    }

    [Test]
    public async Task TryCreateHardFaultEvent_UsesMappedFileResolverWhenFileObjectNameIsUnavailable()
    {
        Span<byte> payload = stackalloc byte[40];
        WriteHardFaultPayload(
            payload,
            initialTimestampQpc: 2_000UL,
            readOffset: 4096UL,
            virtualAddress: 0x1234UL,
            fileObjectKey: 0x5678UL,
            faultingThreadId: 200U,
            byteCount: 2048U
        );

        var matched = KernelEtwEventDecoder.TryCreateHardFaultEvent(
            KernelProviderGuids.PageFault,
            EtwOpcodes.HardFault,
            100U,
            uint.MaxValue,
            payload,
            2_150L,
            TestQpcFrequency,
            static _ => uint.MaxValue,
            static _ => null,
            static (pid, address) => pid == 100U && address == 0x1234UL ? @"C:\Windows\System32\kernel32.dll" : null,
            out var hardFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(hardFaultEvent.FileName).IsEqualTo(@"C:\Windows\System32\kernel32.dll");
    }

    [Test]
    public async Task MappedFilePathResolver_ResolvesCurrentProcessImageFromBaseAddress()
    {
        using var process = Process.GetCurrentProcess();
        var module = process.MainModule;

        await Assert.That(module).IsNotNull();

        var resolver = new MappedFilePathResolver();
        var resolved = resolver.Resolve((uint)process.Id, unchecked((ulong)module!.BaseAddress.ToInt64()));

        await Assert.That(resolved).IsNotNull();
        await Assert.That(Path.GetFullPath(resolved!)).IsEqualTo(Path.GetFullPath(module.FileName));
    }

    [Test]
    public async Task TryCreateSoftPageFaultEvent_MapsTransitionFaultToSoftFaultEvent()
    {
        Span<byte> payload = stackalloc byte[IntPtr.Size * 2];
        WriteSoftPageFaultPayload(payload, virtualAddress: 0x12345678UL, programCounter: 0x22334455UL);

        var matched = KernelEtwEventDecoder.TryCreateSoftPageFaultEvent(
            KernelProviderGuids.PageFault,
            10,
            100U,
            200U,
            payload,
            500L,
            static _ => uint.MaxValue,
            out var softFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(softFaultEvent.ProcessId).IsEqualTo(100U);
        await Assert.That(softFaultEvent.ThreadId).IsEqualTo(200U);
        await Assert.That(softFaultEvent.Kind).IsEqualTo(SoftPageFaultKind.TransitionFault);
        await Assert.That(softFaultEvent.VirtualAddress).IsEqualTo(0x12345678UL);
        await Assert.That(softFaultEvent.ProgramCounter).IsEqualTo(0x22334455UL);
        await Assert.That(softFaultEvent.TimestampQpc).IsEqualTo(500L);
    }

    [Test]
    public async Task TryCreateSoftPageFaultEvent_ResolvesProcessIdFromThreadWhenHeaderPidIsInvalid()
    {
        Span<byte> payload = stackalloc byte[IntPtr.Size * 2];
        WriteSoftPageFaultPayload(payload, virtualAddress: 0x12345678UL, programCounter: 0x22334455UL);

        var matched = KernelEtwEventDecoder.TryCreateSoftPageFaultEvent(
            KernelProviderGuids.PageFault,
            11,
            uint.MaxValue,
            200U,
            payload,
            500L,
            static threadId => threadId == 200U ? 100U : uint.MaxValue,
            out var softFaultEvent
        );

        await Assert.That(matched).IsTrue();
        await Assert.That(softFaultEvent.ProcessId).IsEqualTo(100U);
        await Assert.That(softFaultEvent.Kind).IsEqualTo(SoftPageFaultKind.DemandZeroFault);
    }

    [Test]
    public async Task TryCreateSoftPageFaultEvent_IgnoresHardAndAccessViolationPageFaultTypes()
    {
        var payload = new byte[IntPtr.Size * 2];
        WriteSoftPageFaultPayload(payload, virtualAddress: 0x12345678UL, programCounter: 0x22334455UL);

        foreach (var opcode in new byte[] { 14, 15, 32 })
        {
            var matched = KernelEtwEventDecoder.TryCreateSoftPageFaultEvent(
                KernelProviderGuids.PageFault,
                opcode,
                100U,
                200U,
                payload,
                500L,
                static _ => uint.MaxValue,
                out var softFaultEvent
            );

            await Assert.That(matched).IsFalse();
            await Assert.That(softFaultEvent).IsEqualTo(default(RawSoftPageFaultEvent));
        }
    }

    [Test]
    public async Task VerifyProcessingLoopStartedAsync_PropagatesImmediateWorkerFaults()
    {
        var fault = new InvalidOperationException("boom");

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            KernelEtwSession.VerifyProcessingLoopStartedAsync(Task.FromException(fault), CancellationToken.None)
        );

        await Assert.That(thrown).IsSameReferenceAs(fault);
    }

    [Test]
    public async Task VerifyProcessingLoopStartedAsync_ReturnsWhileWorkerIsStillRunning()
    {
        var blocker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await KernelEtwSession.VerifyProcessingLoopStartedAsync(blocker.Task, CancellationToken.None);

        blocker.SetResult();
    }

    [Test]
    public async Task CallbackContext_ResolvesDistinctDispatchers()
    {
        var firstDispatcher = new KernelEtwEventDispatcher(
            new KernelEtwEventSource(),
            NullLogger.Instance,
            static _ => uint.MaxValue,
            static (_, _) => null,
            static () => TestQpcFrequency
        );
        var secondDispatcher = new KernelEtwEventDispatcher(
            new KernelEtwEventSource(),
            NullLogger.Instance,
            static _ => uint.MaxValue,
            static (_, _) => null,
            static () => TestQpcFrequency
        );
        using var firstContext = new KernelEtwCallbackContext(firstDispatcher);
        using var secondContext = new KernelEtwCallbackContext(secondDispatcher);

        try
        {
            var firstResolved = KernelEtwCallbackContext.TryResolveDispatcher(
                firstContext.UserContext,
                out var firstResolvedDispatcher
            );
            var secondResolved = KernelEtwCallbackContext.TryResolveDispatcher(
                secondContext.UserContext,
                out var secondResolvedDispatcher
            );

            await Assert.That(firstResolved).IsTrue();
            await Assert.That(secondResolved).IsTrue();
            await Assert.That(firstResolvedDispatcher).IsNotSameReferenceAs(secondResolvedDispatcher);
            await Assert.That(firstContext.UserContext).IsNotEqualTo(secondContext.UserContext);
        }
        finally
        {
            await Task.CompletedTask;
        }
    }

    private static void WriteHardFaultPayload(
        Span<byte> payload,
        ulong initialTimestampQpc,
        ulong readOffset,
        ulong virtualAddress,
        ulong fileObjectKey,
        uint faultingThreadId,
        uint byteCount
    )
    {
        BitConverter.TryWriteBytes(payload, initialTimestampQpc);
        BitConverter.TryWriteBytes(payload[8..], readOffset);

        var pointerOffset = 16;
        WriteNativePointer(payload[pointerOffset..], virtualAddress);
        pointerOffset += IntPtr.Size;
        WriteNativePointer(payload[pointerOffset..], fileObjectKey);
        pointerOffset += IntPtr.Size;

        BitConverter.TryWriteBytes(payload[pointerOffset..], faultingThreadId);
        BitConverter.TryWriteBytes(payload[(pointerOffset + sizeof(uint))..], byteCount);
    }

    private static void WriteSoftPageFaultPayload(Span<byte> payload, ulong virtualAddress, ulong programCounter)
    {
        WriteNativePointer(payload, virtualAddress);
        WriteNativePointer(payload[IntPtr.Size..], programCounter);
    }

    private static void WriteFileObjectNamePayload(Span<byte> payload, ulong fileObjectKey, string fileName)
    {
        WriteNativePointer(payload, fileObjectKey);

        var bytesWritten = System.Text.Encoding.Unicode.GetBytes(fileName.AsSpan(), payload[IntPtr.Size..]);
        payload[IntPtr.Size + bytesWritten] = 0;
        payload[IntPtr.Size + bytesWritten + 1] = 0;
    }

    private static void WriteNativePointer(Span<byte> payload, ulong value)
    {
        if (IntPtr.Size == sizeof(ulong))
        {
            BitConverter.TryWriteBytes(payload, value);
            return;
        }

        BitConverter.TryWriteBytes(payload, (uint)value);
    }
}
