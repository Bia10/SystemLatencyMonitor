using System.Runtime.InteropServices;

namespace SystemLatencyMonitor.Kernel.Etw;

internal static class KernelProviderGuids
{
    internal static readonly Guid NtKernelLogger = new(
        0x9E814AAD,
        0x3204,
        0x11D2,
        0x9A,
        0x82,
        0x00,
        0x60,
        0x08,
        0xA8,
        0x69,
        0x39
    );

    internal static readonly Guid PerfInfo = new(
        0xCE1DBFB4,
        0x137E,
        0x4DA6,
        0x87,
        0xB0,
        0x3F,
        0x59,
        0xAA,
        0x10,
        0x2C,
        0xBC
    );

    internal static readonly Guid PageFault = new(
        0x3D6FA8D3,
        0xFE05,
        0x11D0,
        0x9D,
        0xDA,
        0x00,
        0xC0,
        0x4F,
        0xD7,
        0xBA,
        0x7C
    );

    internal static readonly Guid FileIo = new(
        0x90CBDC39,
        0x4A3E,
        0x11D1,
        0x84,
        0xF4,
        0x00,
        0x00,
        0xF8,
        0x04,
        0x64,
        0xE3
    );
}

internal static class KernelKeywords
{
    internal const ulong Interrupt = 0x0000_0040;
    internal const ulong Dpc = 0x0000_0020;
    internal const ulong DiskIO = 0x0000_0100;
    internal const ulong DiskFileIO = 0x0000_0200;
    internal const ulong MemoryPageFaults = 0x0000_1000;
    internal const ulong MemoryHardFaults = 0x0000_2000;
    internal const ulong FileIO = 0x0200_0000;
    internal const ulong FileIOInit = 0x0400_0000;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WnodeHeader
{
    public uint BufferSize;
    public uint ProviderId;
    public ulong HistoricalContext;
    public ulong TimeStamp;
    public Guid Guid;
    public uint ClientContext;
    public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventTraceProperties
{
    public WnodeHeader Wnode;
    public uint BufferSize;
    public uint MinimumBuffers;
    public uint MaximumBuffers;
    public uint MaximumFileSize;
    public uint LogFileMode;
    public uint FlushTimer;
    public uint EnableFlags;
    public int AgeLimit;
    public uint NumberOfBuffers;
    public uint FreeBuffers;
    public uint EventsLost;
    public uint BuffersWritten;
    public uint LogBuffersLost;
    public uint RealTimeBuffersLost;
    public nint LoggerThreadId;
    public uint LogFileNameOffset;
    public uint LoggerNameOffset;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventRecord
{
    public EventHeader EventHeader;
    public EtwBufferContext BufferContext;
    public ushort ExtendedDataCount;
    public ushort UserDataLength;
    public nint ExtendedData;
    public nint UserData;
    public nint UserContext;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventTraceHeader
{
    public ushort Size;
    public ushort FieldTypeFlags;
    public byte Type;
    public byte Level;
    public ushort Version;
    public uint ThreadId;
    public uint ProcessId;
    public long TimeStamp;
    public Guid Guid;
    public uint KernelTime;
    public uint UserTime;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventTrace
{
    public EventTraceHeader Header;
    public uint InstanceId;
    public uint ParentInstanceId;
    public Guid ParentGuid;
    public nint MofData;
    public uint MofLength;
    public EtwBufferContext BufferContext;
}

[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 172)]
internal struct TimeZoneInformation { }

[StructLayout(LayoutKind.Sequential)]
internal struct TraceLogfileHeader
{
    public uint BufferSize;
    public uint Version;
    public uint ProviderVersion;
    public uint NumberOfProcessors;
    public long EndTime;
    public uint TimerResolution;
    public uint MaximumFileSize;
    public uint LogFileMode;
    public uint BuffersWritten;
    public Guid LogInstanceGuid;
    public nint LoggerName;
    public nint LogFileName;
    public TimeZoneInformation TimeZone;
    public long BootTime;
    public long PerfFreq;
    public long StartTime;
    public uint ReservedFlags;
    public uint BuffersLost;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventHeader
{
    public ushort Size;
    public ushort HeaderType;
    public ushort Flags;
    public ushort EventProperty;
    public uint ThreadId;
    public uint ProcessId;
    public long TimeStamp;
    public Guid ProviderId;
    public ushort Id;
    public byte Version;
    public byte Channel;
    public byte Level;
    public byte Opcode;
    public ushort Task;
    public ulong Keyword;
    public uint KernelTime;
    public uint UserTime;
    public Guid ActivityId;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EtwBufferContext
{
    public byte ProcessorNumber;
    public byte Alignment;
    public ushort LoggerId;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventTraceLogFile
{
    public nint LogFileName;
    public nint LoggerName;
    public long CurrentTime;
    public uint BuffersRead;
    public uint ProcessTraceMode;
    public EventTrace CurrentEvent;
    public TraceLogfileHeader LogfileHeader;
    public nint BufferCallback;
    public uint BufferSize;
    public uint Filled;
    public uint EventsLost;
    public nint EventCallback;
    public uint IsKernelTrace;
    public nint Context;
    public nint Reserved;
}

internal sealed partial class NativeEtw : INativeEtwApi
{
    internal const uint ErrorSuccess = 0;
    internal const uint ErrorAlreadyExists = 183;
    internal const uint ErrorCancelled = 1223;
    internal const uint ErrorMoreData = 234;
    internal const uint ThreadQueryLimitedInformation = 0x0800;
    internal const uint ProcessTraceModeRealTime = 0x00000100;
    internal const uint ProcessTraceModeRawTimestamp = 0x00001000;
    internal const uint ProcessTraceModeEventRecord = 0x10000000;
    internal const uint EventTraceRealTimeMode = 0x00000100;
    internal const uint EventTraceSystemLoggerMode = 0x02000000;
    internal const uint EventTraceControlStop = 1;
    internal const uint WnodeFlagTracedGuid = 0x00020000;
    internal const ulong InvalidProcessTraceHandle = ulong.MaxValue;

    public uint StartTrace(out ulong sessionHandle, string sessionName, ref EventTraceProperties properties) =>
        StartTraceCore(out sessionHandle, sessionName, ref properties);

    public uint StopTrace(ulong sessionHandle, string sessionName, ref EventTraceProperties properties) =>
        ControlTraceCore(sessionHandle, sessionName, ref properties, EventTraceControlStop);

    public ulong OpenTrace(ref EventTraceLogFile logFile) => OpenTraceCore(ref logFile);

    public uint ProcessTrace(ulong[] handleArray, uint handleCount, nint startTime, nint endTime) =>
        ProcessTraceCore(handleArray, handleCount, startTime, endTime);

    public uint CloseTrace(ulong traceHandle) => CloseTraceCore(traceHandle);

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "StartTraceW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial uint StartTraceCore(
        out ulong sessionHandle,
        string sessionName,
        ref EventTraceProperties properties
    );

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "ControlTraceW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial uint ControlTraceCore(
        ulong sessionHandle,
        string sessionName,
        ref EventTraceProperties properties,
        uint controlCode
    );

    [LibraryImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)]
    private static partial ulong OpenTraceCore(ref EventTraceLogFile logFile);

    [LibraryImport("advapi32.dll", EntryPoint = "ProcessTrace", SetLastError = true)]
    private static partial uint ProcessTraceCore(ulong[] handleArray, uint handleCount, nint startTime, nint endTime);

    [LibraryImport("advapi32.dll", EntryPoint = "CloseTrace", SetLastError = true)]
    private static partial uint CloseTraceCore(ulong sessionHandle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool QueryPerformanceCounter(out long counter);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool QueryPerformanceFrequency(out long frequency);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial nint OpenThread(
        uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        uint threadId
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial uint GetProcessIdOfThread(nint threadHandle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(nint handle);
}
