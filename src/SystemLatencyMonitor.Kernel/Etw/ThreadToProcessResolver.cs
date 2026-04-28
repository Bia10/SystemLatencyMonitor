using SystemLatencyMonitor.Kernel.PageFaults;

namespace SystemLatencyMonitor.Kernel.Etw;

internal sealed class ThreadToProcessResolver(ThreadProcessRegistry? threadProcessRegistry)
{
    public uint ResolveProcessId(uint threadId)
    {
        if (threadProcessRegistry is not null && threadProcessRegistry.TryResolveProcessId(threadId, out var processId))
        {
            return processId;
        }

        return ResolveProcessIdFromThread(threadId);
    }

    private static uint ResolveProcessIdFromThread(uint threadId)
    {
        var threadHandle = NativeEtw.OpenThread(NativeEtw.ThreadQueryLimitedInformation, false, threadId);
        if (threadHandle == 0)
        {
            return uint.MaxValue;
        }

        try
        {
            var processId = NativeEtw.GetProcessIdOfThread(threadHandle);
            return processId == 0 ? uint.MaxValue : processId;
        }
        finally
        {
            _ = NativeEtw.CloseHandle(threadHandle);
        }
    }
}
