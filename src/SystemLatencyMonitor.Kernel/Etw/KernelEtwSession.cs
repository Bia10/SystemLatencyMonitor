using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Kernel.PageFaults;
using ZLogger;

namespace SystemLatencyMonitor.Kernel.Etw;

internal enum PerfInfoEventKind
{
    None,
    Dpc,
    Isr,
}

public sealed class KernelEtwSession : IKernelEtwSessionController
{
    private const string SessionName = "SystemLatencyMonitor Kernel Session";
    private static readonly TimeSpan StartupFaultProbeWindow = TimeSpan.FromMilliseconds(25);
    private static readonly long DefaultQpcFrequency = QueryQpcFrequency();

    private readonly INativeEtwApi _nativeEtw;
    private readonly ILogger<KernelEtwSession> _logger;
    private readonly KernelEtwEventSource _eventSource;
    private readonly KernelEtwEventDispatcher _eventDispatcher;
    private readonly long _qpcFrequency;
    private long _traceTimestampFrequency;

    private readonly ulong[] _traceHandles = new ulong[1];
    private ulong _sessionHandle;
    private ulong _traceHandle;
    private nint _nativeSessionNameBuffer;
    private Task? _processTask;
    private KernelEtwCallbackContext? _callbackContext;
    private bool _started;

    public KernelEtwSession(
        ThreadProcessRegistry? threadProcessRegistry = null,
        ILogger<KernelEtwSession>? logger = null
    )
        : this(threadProcessRegistry, logger, null, null) { }

    internal KernelEtwSession(
        ThreadProcessRegistry? threadProcessRegistry,
        ILogger<KernelEtwSession>? logger,
        INativeEtwApi? nativeEtw,
        KernelEtwEventDispatcher? eventDispatcher
    )
    {
        _logger = logger ?? NullLogger<KernelEtwSession>.Instance;
        _nativeEtw = nativeEtw ?? new NativeEtw();
        _qpcFrequency = DefaultQpcFrequency;
        _traceTimestampFrequency = _qpcFrequency;

        if (eventDispatcher is null)
        {
            var eventSource = new KernelEtwEventSource();
            var threadToProcessResolver = new ThreadToProcessResolver(threadProcessRegistry);
            var mappedFilePathResolver = new MappedFilePathResolver();
            _eventDispatcher = new KernelEtwEventDispatcher(
                eventSource,
                _logger,
                threadToProcessResolver.ResolveProcessId,
                mappedFilePathResolver.Resolve,
                () => _traceTimestampFrequency
            );
        }
        else
        {
            _eventDispatcher = eventDispatcher;
        }

        _eventSource = _eventDispatcher.EventSource;
    }

    public Observable<RawDpcEvent> DpcEvents => _eventSource.DpcEvents;

    public Observable<RawIsrEvent> IsrEvents => _eventSource.IsrEvents;

    public Observable<RawHardFaultEvent> HardFaultEvents => _eventSource.HardFaultEvents;

    public Observable<RawSoftPageFaultEvent> SoftPageFaultEvents => _eventSource.SoftPageFaultEvents;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            _logger.ZLogDebug($"Kernel ETW session start requested while already running.");
            return;
        }

        _logger.ZLogInformation($"Starting kernel ETW session {SessionName}.");

        try
        {
            _eventDispatcher.ResetSessionState();
            StartKernelSession();

            _nativeSessionNameBuffer = Marshal.StringToHGlobalUni(SessionName);
            var logFile = new EventTraceLogFile
            {
                LoggerName = _nativeSessionNameBuffer,
                ProcessTraceMode =
                    NativeEtw.ProcessTraceModeRealTime
                    | NativeEtw.ProcessTraceModeRawTimestamp
                    | NativeEtw.ProcessTraceModeEventRecord,
                Context = AllocateCallbackContext(),
            };
            unsafe
            {
                logFile.EventCallback = (nint)
                    (delegate* unmanaged<EventRecord*, void>)&KernelEtwEventDispatcher.EventRecordCallback;
                _traceHandle = _nativeEtw.OpenTrace(ref logFile);
            }

            if (_traceHandle == NativeEtw.InvalidProcessTraceHandle)
            {
                _logger.ZLogError($"OpenTraceW failed for the kernel session.");
                throw new InvalidOperationException("OpenTraceW failed for the kernel session.");
            }

            _traceTimestampFrequency = ResolveTraceTimestampFrequency(logFile);

            _started = true;

            _traceHandles[0] = _traceHandle;
            _processTask = Task.Factory.StartNew(
                static state =>
                {
                    var self = (KernelEtwSession)state!;
                    self.ProcessEvents(self._traceHandles);
                },
                this,
                cancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default
            );

            await VerifyProcessingLoopStartedAsync(_processTask, cancellationToken).ConfigureAwait(false);

            _logger.ZLogInformation(
                $"Kernel ETW session started. SessionHandle={_sessionHandle} TraceHandle={_traceHandle} TimestampFrequency={_traceTimestampFrequency}."
            );
        }
        catch
        {
            CleanupFailedStart();
            throw;
        }
    }

    internal static async Task VerifyProcessingLoopStartedAsync(Task processTask, CancellationToken cancellationToken)
    {
        var completedTask = await Task.WhenAny(processTask, Task.Delay(StartupFaultProbeWindow, cancellationToken))
            .ConfigureAwait(false);

        if (completedTask == processTask)
        {
            await processTask.ConfigureAwait(false);
        }
    }

    private void ProcessEvents(ulong[] handles)
    {
        var result = _nativeEtw.ProcessTrace(handles, (uint)handles.Length, nint.Zero, nint.Zero);
        if (result != NativeEtw.ErrorSuccess && result != NativeEtw.ErrorCancelled)
        {
            _logger.ZLogError($"ProcessTrace failed with status {result}.");
            throw new InvalidOperationException($"ProcessTrace failed: {result}.");
        }

        _logger.ZLogInformation($"ProcessTrace exited with status {result}.");
    }

    [SkipLocalsInit]
    private void StartKernelSession()
    {
        unsafe
        {
            var propertiesSize = GetPropertiesBufferSize();
            byte* buffer = stackalloc byte[propertiesSize];
            ref var properties = ref *(EventTraceProperties*)buffer;
            InitializeStartProperties(ref properties, (uint)propertiesSize);

            var result = _nativeEtw.StartTrace(out _sessionHandle, SessionName, ref properties);
            if (result == NativeEtw.ErrorAlreadyExists)
            {
                _logger.ZLogWarning(
                    $"The ETW session {SessionName} already existed. Stopping the orphaned session and retrying."
                );

                var stopResult = StopKernelSession(0);
                if (stopResult != NativeEtw.ErrorSuccess && stopResult != NativeEtw.ErrorMoreData)
                {
                    _logger.ZLogError($"ControlTraceW stop failed with status {stopResult}.");
                    throw new InvalidOperationException($"ControlTraceW stop failed: {stopResult}.");
                }

                InitializeStartProperties(ref properties, (uint)propertiesSize);
                result = _nativeEtw.StartTrace(out _sessionHandle, SessionName, ref properties);
            }

            if (result != NativeEtw.ErrorSuccess)
            {
                _logger.ZLogError($"StartTraceW failed with status {result}.");
                throw new InvalidOperationException($"StartTraceW failed: {result}.");
            }
        }
    }

    private static unsafe void InitializeStartProperties(ref EventTraceProperties properties, uint bufferSize)
    {
        properties = default;
        properties.Wnode.BufferSize = bufferSize;
        properties.Wnode.Guid = Guid.Empty;
        properties.Wnode.ClientContext = 1;
        properties.Wnode.Flags = NativeEtw.WnodeFlagTracedGuid;
        properties.LogFileMode = NativeEtw.EventTraceRealTimeMode | NativeEtw.EventTraceSystemLoggerMode;
        properties.EnableFlags = (uint)(
            KernelKeywords.Dpc
            | KernelKeywords.Interrupt
            | KernelKeywords.DiskIO
            | KernelKeywords.DiskFileIO
            | KernelKeywords.MemoryPageFaults
            | KernelKeywords.MemoryHardFaults
            | KernelKeywords.FileIO
            | KernelKeywords.FileIOInit
        );
        properties.LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        properties.BufferSize = 64;
        properties.MinimumBuffers = 4;
        properties.MaximumBuffers = 16;
    }

    private static unsafe void InitializeStopProperties(ref EventTraceProperties properties, uint bufferSize)
    {
        properties = default;
        properties.Wnode.BufferSize = bufferSize;
        properties.Wnode.Guid = Guid.Empty;
        properties.Wnode.Flags = NativeEtw.WnodeFlagTracedGuid;
        properties.LoggerNameOffset = (uint)sizeof(EventTraceProperties);
    }

    private static unsafe int GetPropertiesBufferSize() =>
        sizeof(EventTraceProperties) + ((SessionName.Length + 1) * sizeof(char));

    [SkipLocalsInit]
    private unsafe uint StopKernelSession(ulong sessionHandle)
    {
        var propertiesSize = GetPropertiesBufferSize();
        byte* buffer = stackalloc byte[propertiesSize];
        ref var properties = ref *(EventTraceProperties*)buffer;
        InitializeStopProperties(ref properties, (uint)propertiesSize);

        return _nativeEtw.StopTrace(sessionHandle, SessionName, ref properties);
    }

    private void CleanupFailedStart()
    {
        _started = false;

        if (_traceHandle != 0 && _traceHandle != NativeEtw.InvalidProcessTraceHandle)
        {
            _ = _nativeEtw.CloseTrace(_traceHandle);
            _traceHandle = 0;
        }

        if (_sessionHandle != 0)
        {
            var stopResult = StopKernelSession(_sessionHandle);
            if (stopResult != NativeEtw.ErrorSuccess && stopResult != NativeEtw.ErrorMoreData)
            {
                _logger.ZLogWarning($"Cleanup stop for ETW session {SessionName} returned status {stopResult}.");
            }

            _sessionHandle = 0;
        }

        if (_nativeSessionNameBuffer != 0)
        {
            Marshal.FreeHGlobal(_nativeSessionNameBuffer);
            _nativeSessionNameBuffer = 0;
        }

        FreeCallbackContext();

        _processTask = null;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        var processTask = _processTask;
        if (!_started && processTask is null)
        {
            return;
        }

        _logger.ZLogInformation($"Stopping kernel ETW session {SessionName}.");

        if (_sessionHandle != 0)
        {
            var stopResult = StopKernelSession(_sessionHandle);
            if (stopResult != NativeEtw.ErrorSuccess && stopResult != NativeEtw.ErrorMoreData)
            {
                _logger.ZLogWarning($"ControlTraceW stop during shutdown returned status {stopResult}.");
            }

            _sessionHandle = 0;
        }

        if (_traceHandle != 0 && _traceHandle != NativeEtw.InvalidProcessTraceHandle)
        {
            _ = _nativeEtw.CloseTrace(_traceHandle);
            _traceHandle = 0;
        }

        if (processTask is not null)
        {
            try
            {
                await processTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                _logger.ZLogError(ex, $"ETW processing task faulted during shutdown.");
                throw;
            }
        }

        if (_nativeSessionNameBuffer != 0)
        {
            Marshal.FreeHGlobal(_nativeSessionNameBuffer);
            _nativeSessionNameBuffer = 0;
        }

        _processTask = null;
        FreeCallbackContext();
        _started = false;
        _logger.ZLogInformation($"Kernel ETW session stopped.");
    }

    private nint AllocateCallbackContext()
    {
        if (_callbackContext is not null)
        {
            throw new InvalidOperationException("ETW callback context is already allocated.");
        }

        _callbackContext = new KernelEtwCallbackContext(_eventDispatcher);
        return _callbackContext.UserContext;
    }

    private void FreeCallbackContext()
    {
        if (_callbackContext is null)
        {
            return;
        }

        _callbackContext.Dispose();
        _callbackContext = null;
    }

    private static long QueryQpcFrequency() => NativeEtw.QueryPerformanceFrequency(out var frequency) ? frequency : 0L;

    private long ResolveTraceTimestampFrequency(EventTraceLogFile logFile)
    {
        var traceFrequency = logFile.LogfileHeader.PerfFreq;
        if (traceFrequency > 0)
        {
            return traceFrequency;
        }

        _logger.ZLogWarning(
            $"OpenTraceW did not report a timestamp frequency; falling back to QueryPerformanceFrequency={_qpcFrequency}."
        );
        return _qpcFrequency;
    }

    public async ValueTask DisposeAsync()
    {
        _logger.ZLogInformation($"Disposing kernel ETW session.");
        await StopAsync().ConfigureAwait(false);
        _eventSource.Complete();
        _logger.ZLogInformation($"Kernel ETW session disposed.");
    }
}
