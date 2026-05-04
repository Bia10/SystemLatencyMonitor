using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Kernel.PageFaults;
using ZLogger;

namespace SystemLatencyMonitor.Kernel.Etw;

internal sealed class KernelEtwEventDispatcher
{
    private readonly KernelEtwEventSource _eventSource;
    private readonly FileObjectNameRegistry _fileObjectNames = new();
    private readonly ILogger _logger;
    private readonly Func<uint, uint> _resolveProcessIdFromThread;
    private readonly Func<uint, ulong, string?> _resolveMappedFilePath;
    private readonly Func<long> _getTraceTimestampFrequency;
    private int _loggedFirstDpc;
    private int _loggedFirstIsr;
    private int _loggedFirstHardFault;
    private int _loggedFirstSoftFault;

    public KernelEtwEventDispatcher(
        KernelEtwEventSource eventSource,
        ILogger logger,
        Func<uint, uint> resolveProcessIdFromThread,
        Func<uint, ulong, string?> resolveMappedFilePath,
        Func<long> getTraceTimestampFrequency
    )
    {
        _eventSource = eventSource;
        _logger = logger;
        _resolveProcessIdFromThread = resolveProcessIdFromThread;
        _resolveMappedFilePath = resolveMappedFilePath;
        _getTraceTimestampFrequency = getTraceTimestampFrequency;
    }

    public KernelEtwEventSource EventSource => _eventSource;

    public void ResetSessionState()
    {
        _fileObjectNames.Clear();
        _loggedFirstDpc = 0;
        _loggedFirstIsr = 0;
        _loggedFirstHardFault = 0;
        _loggedFirstSoftFault = 0;
    }

    [UnmanagedCallersOnly]
    [SkipLocalsInit]
    internal static unsafe void EventRecordCallback(EventRecord* eventRecord)
    {
        if (eventRecord is null)
        {
            return;
        }

        if (!KernelEtwCallbackContext.TryResolveDispatcher(eventRecord->UserContext, out var dispatcher))
        {
            return;
        }

        var payload = new ReadOnlySpan<byte>((void*)eventRecord->UserData, eventRecord->UserDataLength);
        dispatcher.HandleKernelEvent(
            eventRecord->EventHeader.ProviderId,
            eventRecord->EventHeader.Opcode,
            eventRecord->EventHeader.ProcessId,
            eventRecord->EventHeader.ThreadId,
            payload,
            eventRecord->EventHeader.TimeStamp,
            eventRecord->BufferContext.ProcessorNumber
        );
    }

    private void HandleKernelEvent(
        Guid providerId,
        byte opcode,
        uint processId,
        uint threadId,
        ReadOnlySpan<byte> payload,
        long timestampQpc,
        byte cpuIndex
    )
    {
        if (TryApplyFileObjectNameUpdate(providerId, opcode, payload))
        {
            return;
        }

        var traceTimestampFrequency = _getTraceTimestampFrequency();
        if (
            KernelEtwEventDecoder.TryCreateHardFaultEvent(
                providerId,
                opcode,
                processId,
                threadId,
                payload,
                timestampQpc,
                traceTimestampFrequency,
                _resolveProcessIdFromThread,
                _fileObjectNames.Resolve,
                _resolveMappedFilePath,
                out var hardFaultEvent
            )
        )
        {
            _eventSource.Publish(hardFaultEvent);
            if (Interlocked.Exchange(ref _loggedFirstHardFault, 1) == 0)
            {
                _logger.ZLogInformation(
                    $"First hard fault event received. Pid={hardFaultEvent.ProcessId} Tid={hardFaultEvent.ThreadId} ElapsedMs={hardFaultEvent.ElapsedMilliseconds:F3} ByteCount={hardFaultEvent.ByteCount}."
                );
            }

            return;
        }

        if (
            KernelEtwEventDecoder.TryCreateSoftPageFaultEvent(
                providerId,
                opcode,
                processId,
                threadId,
                payload,
                timestampQpc,
                _resolveProcessIdFromThread,
                out var softFaultEvent
            )
        )
        {
            _eventSource.Publish(softFaultEvent);
            if (Interlocked.Exchange(ref _loggedFirstSoftFault, 1) == 0)
            {
                _logger.ZLogInformation(
                    $"First soft page-fault event received. Pid={softFaultEvent.ProcessId} Tid={softFaultEvent.ThreadId} Kind={softFaultEvent.Kind}."
                );
            }

            return;
        }

        if (
            !KernelEtwEventDecoder.TryReadPerfInfoPayload(
                payload,
                timestampQpc,
                out var routineAddress,
                out var elapsedQpcTicks
            )
        )
        {
            return;
        }

        var durationMicroseconds = KernelEtwEventDecoder.TimestampTicksToMicroseconds(
            elapsedQpcTicks,
            traceTimestampFrequency
        );

        if (
            !KernelEtwEventDecoder.TryCreatePerfInfoEvent(
                providerId,
                opcode,
                routineAddress,
                elapsedQpcTicks,
                durationMicroseconds,
                cpuIndex,
                timestampQpc,
                out var eventKind,
                out var dpcEvent,
                out var isrEvent
            )
        )
        {
            return;
        }

        switch (eventKind)
        {
            case PerfInfoEventKind.Dpc:
                _eventSource.Publish(dpcEvent);
                if (Interlocked.Exchange(ref _loggedFirstDpc, 1) == 0)
                {
                    _logger.ZLogInformation(
                        $"First DPC event received. Opcode={(int)opcode} Routine={dpcEvent.RoutineAddress} ElapsedTicks={dpcEvent.ElapsedQpcTicks}."
                    );
                }
                break;

            case PerfInfoEventKind.Isr:
                _eventSource.Publish(isrEvent);
                if (Interlocked.Exchange(ref _loggedFirstIsr, 1) == 0)
                {
                    _logger.ZLogInformation(
                        $"First ISR event received. Opcode={(int)opcode} Routine={isrEvent.RoutineAddress} ElapsedTicks={isrEvent.ElapsedQpcTicks}."
                    );
                }
                break;
        }
    }

    private bool TryApplyFileObjectNameUpdate(Guid providerId, byte opcode, ReadOnlySpan<byte> payload)
    {
        if (providerId != KernelProviderGuids.FileIo)
        {
            return false;
        }

        switch (opcode)
        {
            case 0:
            case 32:
            case 36:
                if (
                    KernelEtwEventDecoder.TryReadFileObjectNamePayload(payload, out var fileObjectKey, out var fileName)
                )
                {
                    _fileObjectNames.Track(fileObjectKey, fileName);
                    return true;
                }

                return false;

            case 35:
                if (KernelEtwEventDecoder.TryReadFileObjectNamePayload(payload, out var deletedFileObjectKey, out _))
                {
                    _fileObjectNames.Remove(deletedFileObjectKey);
                    return true;
                }

                return false;

            default:
                return false;
        }
    }
}

internal sealed class KernelEtwCallbackContext : IDisposable
{
    private GCHandle _handle;

    public KernelEtwCallbackContext(KernelEtwEventDispatcher dispatcher)
    {
        Dispatcher = dispatcher;
        _handle = GCHandle.Alloc(this);
    }

    public KernelEtwEventDispatcher Dispatcher { get; }

    public nint UserContext => GCHandle.ToIntPtr(_handle);

    public void Dispose()
    {
        if (!_handle.IsAllocated)
        {
            return;
        }

        _handle.Free();
        _handle = default;
    }

    internal static bool TryResolveDispatcher(
        nint userContext,
        [NotNullWhen(true)] out KernelEtwEventDispatcher? dispatcher
    )
    {
        dispatcher = null;
        if (userContext == 0)
        {
            return false;
        }

        var handle = GCHandle.FromIntPtr(userContext);
        if (!handle.IsAllocated || handle.Target is not KernelEtwCallbackContext context)
        {
            return false;
        }

        dispatcher = context.Dispatcher;
        return true;
    }
}
