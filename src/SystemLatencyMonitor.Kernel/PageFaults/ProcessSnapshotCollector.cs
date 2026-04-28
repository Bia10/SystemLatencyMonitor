using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Kernel.PageFaults;

public sealed partial class ProcessSnapshotCollector : IProcessSnapshotRunner, IProcessSnapshotProvider
{
    private const int SystemProcessInformation = 5;
    private const int InitialTrackedThreads = 65_536;
    private const int InitialQueryBufferSize = 64 * 1024;
    private const int InitialSnapshotBufferSize = 512;
    private const uint StatusInfoLengthMismatch = 0xC0000004;

    private readonly Subject<Unit> _snapshotCompleted = new();
    private readonly PeriodicTimer _timer;
    private readonly ProcessNameRegistry _registry;
    private readonly ThreadProcessRegistry? _threadRegistry;
    private readonly object _snapshotGate = new();
    private readonly Dictionary<int, ProcessMemorySnapshot> _latestSnapshotsByPid = new(InitialSnapshotBufferSize);
    private readonly Dictionary<uint, uint> _threadProcessMap = new(InitialTrackedThreads);
    private byte[] _queryBuffer = ArrayPool<byte>.Shared.Rent(InitialQueryBufferSize);
    private ProcessMemorySnapshot[] _resultBuffer = ArrayPool<ProcessMemorySnapshot>.Shared.Rent(
        InitialSnapshotBufferSize
    );

    public ProcessSnapshotCollector(
        ProcessNameRegistry registry,
        TimeSpan interval,
        ThreadProcessRegistry? threadRegistry = null
    )
    {
        _registry = registry;
        _timer = new PeriodicTimer(interval);
        _threadRegistry = threadRegistry;
    }

    public Observable<Unit> SnapshotCompleted => _snapshotCompleted;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            CollectAndPublish();

            while (await _timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                CollectAndPublish();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private unsafe void CollectAndPublish()
    {
        uint needed = 0;
        _ = NtQuerySystemInformation(SystemProcessInformation, null, 0, ref needed);
        if (needed == 0)
        {
            return;
        }

        EnsureQueryBufferCapacity((int)needed + 4096);

        while (true)
        {
            uint status;
            fixed (byte* buffer = _queryBuffer)
            {
                status = NtQuerySystemInformation(
                    SystemProcessInformation,
                    buffer,
                    (uint)_queryBuffer.Length,
                    ref needed
                );
                if (status == 0)
                {
                    var count = Parse(buffer, _queryBuffer.Length);
                    _threadRegistry?.ReplaceFrom(_threadProcessMap);
                    PublishLatestSnapshots(count);
                    return;
                }
            }

            if (status != StatusInfoLengthMismatch || needed == 0)
            {
                return;
            }

            EnsureQueryBufferCapacity((int)needed + 4096);
        }
    }

    private void EnsureQueryBufferCapacity(int requiredLength)
    {
        if (_queryBuffer.Length >= requiredLength)
        {
            return;
        }

        var replacement = ArrayPool<byte>.Shared.Rent(requiredLength);
        ArrayPool<byte>.Shared.Return(_queryBuffer);
        _queryBuffer = replacement;
    }

    [SkipLocalsInit]
    private unsafe int Parse(byte* buffer, int bufferLength)
    {
        var count = 0;
        var cursor = buffer;
        _threadProcessMap.Clear();

        while (cursor < buffer + bufferLength)
        {
            ref readonly var info = ref *(SystemProcessInfoParser.SystemProcessInformationNative*)cursor;
            var pid = (int)info.UniqueProcessId;

            if (_threadRegistry is not null && pid >= 0)
            {
                SystemProcessInfoParser.RecordThreadsForProcess(
                    cursor + sizeof(SystemProcessInfoParser.SystemProcessInformationNative),
                    info.NumberOfThreads,
                    (uint)pid,
                    _threadProcessMap
                );
            }

            if (
                SystemProcessInfoParser.TryGetProcessName(
                    info.ImageName.Buffer,
                    info.ImageName.Length,
                    pid,
                    out var processName
                )
            )
            {
                EnsureResultBufferCapacity(count + 1);
                var nameIndex = _registry.Register(processName);
                _resultBuffer[count++] = new ProcessMemorySnapshot(
                    pid,
                    nameIndex,
                    (ulong)info.WorkingSetSize,
                    (ulong)info.PagefileUsage,
                    (ulong)info.PrivatePageCount
                );
            }

            if (info.NextEntryOffset == 0)
            {
                break;
            }

            cursor += info.NextEntryOffset;
        }

        return count;
    }

    private void PublishLatestSnapshots(int count)
    {
        lock (_snapshotGate)
        {
            _latestSnapshotsByPid.Clear();
            for (var index = 0; index < count; index++)
            {
                var snapshot = _resultBuffer[index];
                _latestSnapshotsByPid[snapshot.Pid] = snapshot;
            }
        }

        _snapshotCompleted.OnNext(default);
    }

    public void CopyLatestSnapshotsTo(IDictionary<int, ProcessMemorySnapshot> target)
    {
        lock (_snapshotGate)
        {
            target.Clear();
            foreach (var pair in _latestSnapshotsByPid)
            {
                target[pair.Key] = pair.Value;
            }
        }
    }

    private void EnsureResultBufferCapacity(int requiredLength)
    {
        if (_resultBuffer.Length >= requiredLength)
        {
            return;
        }

        var replacement = ArrayPool<ProcessMemorySnapshot>.Shared.Rent(requiredLength);
        Array.Copy(_resultBuffer, replacement, _resultBuffer.Length);
        ArrayPool<ProcessMemorySnapshot>.Shared.Return(_resultBuffer);
        _resultBuffer = replacement;
    }

    [LibraryImport("ntdll.dll")]
    private static unsafe partial uint NtQuerySystemInformation(
        int systemInformationClass,
        byte* systemInformation,
        uint systemInformationLength,
        ref uint returnLength
    );

    public ValueTask DisposeAsync()
    {
        _snapshotCompleted.OnCompleted();
        _timer.Dispose();
        if (_queryBuffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_queryBuffer);
            _queryBuffer = Array.Empty<byte>();
        }

        if (_resultBuffer.Length > 0)
        {
            ArrayPool<ProcessMemorySnapshot>.Shared.Return(_resultBuffer);
            _resultBuffer = Array.Empty<ProcessMemorySnapshot>();
        }

        return ValueTask.CompletedTask;
    }
}
