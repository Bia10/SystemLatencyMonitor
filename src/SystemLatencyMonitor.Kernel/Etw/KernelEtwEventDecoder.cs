using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.Kernel.Etw;

internal static class KernelEtwEventDecoder
{
    private const uint SystemProcessId = 4U;

    internal static bool TryReadPerfInfoPayload(
        ReadOnlySpan<byte> payload,
        long eventTimestampQpc,
        out ulong routineAddress,
        out uint elapsedQpcTicks
    )
    {
        routineAddress = 0;
        elapsedQpcTicks = 0;

        var minimumLength = sizeof(ulong) + IntPtr.Size;
        if (payload.Length < minimumLength)
        {
            return false;
        }

        var initialTimestampQpc = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        routineAddress =
            IntPtr.Size == sizeof(ulong)
                ? BinaryPrimitives.ReadUInt64LittleEndian(payload[sizeof(ulong)..])
                : BinaryPrimitives.ReadUInt32LittleEndian(payload[sizeof(ulong)..]);

        return TryCalculateElapsedQpcTicks(eventTimestampQpc, initialTimestampQpc, out elapsedQpcTicks);
    }

    internal static bool TryReadHardFaultPayload(
        ReadOnlySpan<byte> payload,
        long eventTimestampQpc,
        long timestampFrequency,
        out double elapsedMilliseconds,
        out ulong readOffset,
        out ulong virtualAddress,
        out ulong fileObjectKey,
        out uint faultingThreadId,
        out uint byteCount
    )
    {
        elapsedMilliseconds = 0D;
        readOffset = 0;
        virtualAddress = 0;
        fileObjectKey = 0;
        faultingThreadId = 0;
        byteCount = 0;

        var minimumLength = (sizeof(ulong) * 2) + (IntPtr.Size * 2) + (sizeof(uint) * 2);
        if (payload.Length < minimumLength)
        {
            return false;
        }

        var initialTimestampQpc = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        if (!TryCalculateElapsedQpcTicks64(eventTimestampQpc, initialTimestampQpc, out var elapsedQpcTicks))
        {
            return false;
        }

        elapsedMilliseconds = TimestampTicksToMilliseconds(elapsedQpcTicks, timestampFrequency);
        readOffset = BinaryPrimitives.ReadUInt64LittleEndian(payload[8..]);
        var pointerOffset = sizeof(ulong) * 2;
        virtualAddress = ReadNativePointer(payload[pointerOffset..]);
        pointerOffset += IntPtr.Size;
        fileObjectKey = ReadNativePointer(payload[pointerOffset..]);
        pointerOffset += IntPtr.Size;
        faultingThreadId = BinaryPrimitives.ReadUInt32LittleEndian(payload[pointerOffset..]);
        byteCount = BinaryPrimitives.ReadUInt32LittleEndian(payload[(pointerOffset + sizeof(uint))..]);
        return true;
    }

    internal static bool TryReadSoftPageFaultPayload(
        ReadOnlySpan<byte> payload,
        out ulong virtualAddress,
        out ulong programCounter
    )
    {
        virtualAddress = 0;
        programCounter = 0;

        if (payload.Length < IntPtr.Size * 2)
        {
            return false;
        }

        virtualAddress = ReadNativePointer(payload);
        programCounter = ReadNativePointer(payload[IntPtr.Size..]);
        return true;
    }

    internal static bool TryReadFileObjectNamePayload(
        ReadOnlySpan<byte> payload,
        out ulong fileObjectKey,
        out string fileName
    )
    {
        fileObjectKey = 0;
        fileName = string.Empty;

        if (payload.Length < IntPtr.Size + sizeof(char))
        {
            return false;
        }

        fileObjectKey = ReadNativePointer(payload);
        var nameBytes = payload[IntPtr.Size..];
        if ((nameBytes.Length & 1) != 0)
        {
            return false;
        }

        var nameChars = MemoryMarshal.Cast<byte, char>(nameBytes);
        var terminatorIndex = nameChars.IndexOf('\0');
        if (terminatorIndex < 0)
        {
            terminatorIndex = nameChars.Length;
        }

        if (terminatorIndex == 0)
        {
            return false;
        }

        fileName = new string(nameChars[..terminatorIndex]);
        return true;
    }

    internal static bool TryCreateHardFaultEvent(
        Guid providerId,
        byte opcode,
        uint processId,
        uint threadId,
        ReadOnlySpan<byte> payload,
        long timestampQpc,
        long timestampFrequency,
        Func<uint, uint> resolveProcessIdFromThread,
        out RawHardFaultEvent hardFaultEvent
    ) =>
        TryCreateHardFaultEvent(
            providerId,
            opcode,
            processId,
            threadId,
            payload,
            timestampQpc,
            timestampFrequency,
            resolveProcessIdFromThread,
            static _ => null,
            static (_, _) => null,
            out hardFaultEvent
        );

    internal static bool TryCreateHardFaultEvent(
        Guid providerId,
        byte opcode,
        uint processId,
        uint threadId,
        ReadOnlySpan<byte> payload,
        long timestampQpc,
        long timestampFrequency,
        Func<uint, uint> resolveProcessIdFromThread,
        Func<ulong, string?> resolveFileNameFromFileObject,
        Func<uint, ulong, string?> resolveFileNameFromProcessAddress,
        out RawHardFaultEvent hardFaultEvent
    )
    {
        hardFaultEvent = default;

        if (providerId != KernelProviderGuids.PageFault || opcode != EtwOpcodes.HardFault)
        {
            return false;
        }

        if (
            !TryReadHardFaultPayload(
                payload,
                timestampQpc,
                timestampFrequency,
                out var elapsedMilliseconds,
                out var readOffset,
                out var virtualAddress,
                out var fileObjectKey,
                out var faultingThreadId,
                out var byteCount
            )
        )
        {
            return false;
        }

        var effectiveThreadId = faultingThreadId is 0U or uint.MaxValue ? threadId : faultingThreadId;
        var resolvedProcessId = ResolveHardFaultProcessId(processId, effectiveThreadId, resolveProcessIdFromThread);
        var resolvedFileName = ResolveHardFaultFileName(
            fileObjectKey,
            resolvedProcessId,
            virtualAddress,
            resolveFileNameFromFileObject,
            resolveFileNameFromProcessAddress
        );

        hardFaultEvent = new RawHardFaultEvent(
            resolvedProcessId,
            effectiveThreadId,
            elapsedMilliseconds,
            readOffset,
            virtualAddress,
            fileObjectKey,
            byteCount,
            timestampQpc,
            resolvedFileName
        );
        return true;
    }

    internal static bool TryCreateSoftPageFaultEvent(
        Guid providerId,
        byte opcode,
        uint processId,
        uint threadId,
        ReadOnlySpan<byte> payload,
        long timestampQpc,
        Func<uint, uint> resolveProcessIdFromThread,
        out RawSoftPageFaultEvent softFaultEvent
    )
    {
        softFaultEvent = default;

        if (providerId != KernelProviderGuids.PageFault || !TryMapSoftPageFaultKind(opcode, out var kind))
        {
            return false;
        }

        if (!TryReadSoftPageFaultPayload(payload, out var virtualAddress, out var programCounter))
        {
            return false;
        }

        softFaultEvent = new RawSoftPageFaultEvent(
            ResolveProcessId(processId, threadId, resolveProcessIdFromThread, fallbackProcessId: SystemProcessId),
            threadId,
            kind,
            virtualAddress,
            programCounter,
            timestampQpc
        );
        return true;
    }

    internal static bool TryCalculateElapsedQpcTicks(
        long eventTimestampQpc,
        ulong initialTimestampQpc,
        out uint elapsedQpcTicks
    )
    {
        elapsedQpcTicks = 0;
        if (!TryCalculateElapsedQpcTicks64(eventTimestampQpc, initialTimestampQpc, out var elapsed))
        {
            return false;
        }

        if (elapsed > uint.MaxValue)
        {
            return false;
        }

        elapsedQpcTicks = (uint)elapsed;
        return true;
    }

    internal static bool TryCalculateElapsedQpcTicks64(
        long eventTimestampQpc,
        ulong initialTimestampQpc,
        out long elapsedQpcTicks
    )
    {
        elapsedQpcTicks = 0;
        if (initialTimestampQpc > long.MaxValue)
        {
            return false;
        }

        var initialTimestamp = (long)initialTimestampQpc;
        if (eventTimestampQpc < initialTimestamp)
        {
            return false;
        }

        elapsedQpcTicks = eventTimestampQpc - initialTimestamp;
        return true;
    }

    internal static bool TryCreatePerfInfoEvent(
        Guid providerId,
        byte opcode,
        ulong routineAddress,
        uint elapsedQpcTicks,
        double durationMicroseconds,
        byte cpuIndex,
        long timestampQpc,
        out PerfInfoEventKind eventKind,
        out RawDpcEvent dpcEvent,
        out RawIsrEvent isrEvent
    )
    {
        dpcEvent = default;
        isrEvent = default;
        eventKind = PerfInfoEventKind.None;

        if (providerId != KernelProviderGuids.PerfInfo)
        {
            return false;
        }

        switch (opcode)
        {
            case EtwOpcodes.DpcStart:
            case EtwOpcodes.DpcEnd:
                eventKind = PerfInfoEventKind.Dpc;
                dpcEvent = new RawDpcEvent(
                    routineAddress,
                    elapsedQpcTicks,
                    cpuIndex,
                    timestampQpc,
                    durationMicroseconds
                );
                return true;

            case EtwOpcodes.IsrEnd:
                eventKind = PerfInfoEventKind.Isr;
                isrEvent = new RawIsrEvent(
                    routineAddress,
                    elapsedQpcTicks,
                    cpuIndex,
                    timestampQpc,
                    durationMicroseconds
                );
                return true;

            default:
                return false;
        }
    }

    private static ulong ReadNativePointer(ReadOnlySpan<byte> payload) =>
        IntPtr.Size == sizeof(ulong)
            ? BinaryPrimitives.ReadUInt64LittleEndian(payload)
            : BinaryPrimitives.ReadUInt32LittleEndian(payload);

    internal static double TimestampTicksToMicroseconds(long timestampTicks, long frequency) =>
        frequency <= 0 ? 0D : timestampTicks * 1_000_000D / frequency;

    internal static double TimestampTicksToMilliseconds(long timestampTicks, long frequency) =>
        frequency <= 0 ? 0D : timestampTicks * 1_000D / frequency;

    private static bool TryMapSoftPageFaultKind(byte opcode, out SoftPageFaultKind kind)
    {
        kind = default;

        switch (opcode)
        {
            case 10:
                kind = SoftPageFaultKind.TransitionFault;
                return true;
            case 11:
                kind = SoftPageFaultKind.DemandZeroFault;
                return true;
            case 12:
                kind = SoftPageFaultKind.CopyOnWrite;
                return true;
            case 13:
                kind = SoftPageFaultKind.GuardPageFault;
                return true;
            default:
                return false;
        }
    }

    private static string? ResolveHardFaultFileName(
        ulong fileObjectKey,
        uint processId,
        ulong virtualAddress,
        Func<ulong, string?> resolveFileNameFromFileObject,
        Func<uint, ulong, string?> resolveFileNameFromProcessAddress
    )
    {
        if (fileObjectKey is not 0UL and not ulong.MaxValue)
        {
            var fileName = resolveFileNameFromFileObject(fileObjectKey);
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                return fileName;
            }
        }

        if (processId is 0U or uint.MaxValue || virtualAddress == 0UL)
        {
            return null;
        }

        var mappedFileName = resolveFileNameFromProcessAddress(processId, virtualAddress);
        return string.IsNullOrWhiteSpace(mappedFileName) ? null : mappedFileName;
    }

    private static uint ResolveHardFaultProcessId(
        uint processId,
        uint threadId,
        Func<uint, uint> resolveProcessIdFromThread
    )
    {
        // The hard-fault payload identifies the thread that actually stalled, which is
        // more precise than the event header when completion runs under a different context.
        var resolvedProcessId = ResolveProcessIdFromThread(threadId, resolveProcessIdFromThread);
        if (resolvedProcessId is not 0U and not uint.MaxValue && resolvedProcessId <= int.MaxValue)
        {
            return resolvedProcessId;
        }

        if (processId is not 0U and not uint.MaxValue && processId <= int.MaxValue)
        {
            return processId;
        }

        return resolvedProcessId is not 0U and not uint.MaxValue && resolvedProcessId <= int.MaxValue
            ? resolvedProcessId
            : SystemProcessId;
    }

    private static uint ResolveProcessId(
        uint processId,
        uint threadId,
        Func<uint, uint> resolveProcessIdFromThread,
        uint fallbackProcessId
    )
    {
        if (processId is not 0U and not uint.MaxValue && processId <= int.MaxValue)
        {
            return processId;
        }

        var resolvedProcessId = ResolveProcessIdFromThread(threadId, resolveProcessIdFromThread);
        return resolvedProcessId is not 0U and not uint.MaxValue && resolvedProcessId <= int.MaxValue
            ? resolvedProcessId
            : fallbackProcessId;
    }

    private static uint ResolveProcessIdFromThread(uint threadId, Func<uint, uint> resolveProcessIdFromThread)
    {
        if (threadId is 0U or uint.MaxValue)
        {
            return uint.MaxValue;
        }

        return resolveProcessIdFromThread(threadId);
    }
}
