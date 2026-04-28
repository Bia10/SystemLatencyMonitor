namespace SystemLatencyMonitor.Kernel.Etw;

internal interface INativeEtwApi
{
    uint StartTrace(out ulong sessionHandle, string sessionName, ref EventTraceProperties properties);

    uint StopTrace(ulong sessionHandle, string sessionName, ref EventTraceProperties properties);

    ulong OpenTrace(ref EventTraceLogFile logFile);

    uint ProcessTrace(ulong[] handleArray, uint handleCount, nint startTime, nint endTime);

    uint CloseTrace(ulong traceHandle);
}
