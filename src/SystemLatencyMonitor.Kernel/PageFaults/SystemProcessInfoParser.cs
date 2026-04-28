using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SystemLatencyMonitor.Kernel.PageFaults;

/// <summary>
/// Pure parsing helpers for SYSTEM_PROCESS_INFORMATION native structures. These methods are
/// stateless and can be tested independently of the snapshot-collector scheduling machinery.
/// </summary>
internal static class SystemProcessInfoParser
{
    /// <summary>
    /// Resolves a display name for a process entry. Returns <see langword="true"/> when a name
    /// is available and writes the result to <paramref name="processName"/>. The returned span is
    /// either a view into the native image-name buffer (valid only while the native buffer is
    /// pinned) or a literal string for the well-known system PIDs 0 (Idle) and 4 (System).
    /// </summary>
    internal static unsafe bool TryGetProcessName(
        nint imageNameBuffer,
        ushort imageNameLength,
        int pid,
        out ReadOnlySpan<char> processName
    )
    {
        if (imageNameBuffer != nint.Zero && imageNameLength > 0)
        {
            processName = new ReadOnlySpan<char>((void*)imageNameBuffer, imageNameLength / 2);
            return true;
        }

        processName = pid switch
        {
            0 => "Idle".AsSpan(),
            4 => "System".AsSpan(),
            _ => default,
        };

        return !processName.IsEmpty;
    }

    /// <summary>
    /// Populates <paramref name="threadMap"/> with thread-to-process-id mappings from the thread
    /// entries embedded immediately after the process-info structure at <paramref name="threadsStart"/>.
    /// </summary>
    [SkipLocalsInit]
    internal static unsafe void RecordThreadsForProcess(
        byte* threadsStart,
        uint threadCount,
        uint processId,
        Dictionary<uint, uint> threadMap
    )
    {
        var threadCursor = threadsStart;
        for (var index = 0U; index < threadCount; index++)
        {
            ref readonly var threadInfo = ref *(SystemThreadInformationNative*)threadCursor;
            var rawThreadId = (nuint)threadInfo.ClientId.UniqueThread;
            if (rawThreadId is > 0 and <= uint.MaxValue)
            {
                threadMap[(uint)rawThreadId] = processId;
            }

            threadCursor += sizeof(SystemThreadInformationNative);
        }
    }

    // Native struct definitions for SYSTEM_PROCESS_INFORMATION and embedded types.
    // These are Windows-internal structures; layouts must match the 64-bit kernel ABI exactly.

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct SystemProcessInformationNative
    {
        public uint NextEntryOffset;
        public uint NumberOfThreads;
        public fixed byte Reserved1[48];
        public UnicodeString ImageName;
        public int BasePriority;
        public nint UniqueProcessId;
        public nint Reserved2;
        public uint HandleCount;
        public uint SessionId;
        public nint Reserved3;
        public nuint PeakVirtualSize;
        public nuint VirtualSize;
        public uint Reserved4;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nint Reserved5;
        public nuint QuotaPeakPagedPoolUsage;
        public nint Reserved6;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivatePageCount;
        public fixed long Reserved7[6];
        public uint PageFaultCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ClientIdNative
    {
        public nint UniqueProcess;
        public nint UniqueThread;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SystemThreadInformationNative
    {
        public long KernelTime;
        public long UserTime;
        public long CreateTime;
        public uint WaitTime;
        public nint StartAddress;
        public ClientIdNative ClientId;
        public int Priority;
        public int BasePriority;
        public uint ContextSwitches;
        public uint ThreadState;
        public uint WaitReason;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public nint Buffer;
    }
}
