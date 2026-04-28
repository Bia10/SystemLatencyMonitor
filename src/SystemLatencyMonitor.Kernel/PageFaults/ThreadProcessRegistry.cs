namespace SystemLatencyMonitor.Kernel.PageFaults;

public sealed class ThreadProcessRegistry
{
    private const int MaxRetainedThreadMappings = 262_144;
    private const int RetainedSnapshotGenerations = 120;
    private const int CompactEveryGenerations = 16;

    private readonly object _gate = new();
    private readonly Dictionary<uint, ThreadProcessMapping> _processIdsByThreadId = new(65_536);
    private readonly List<uint> _removeBuffer = new(1024);
    private int _generation;

    public void ReplaceFrom(Dictionary<uint, uint> mappings)
    {
        lock (_gate)
        {
            unchecked
            {
                _generation++;
            }

            foreach (var mapping in mappings)
            {
                _processIdsByThreadId[mapping.Key] = new ThreadProcessMapping(mapping.Value, _generation);
            }

            if ((_generation % CompactEveryGenerations) == 0 || _processIdsByThreadId.Count > MaxRetainedThreadMappings)
            {
                CompactStaleMappings();
            }
        }
    }

    public bool TryResolveProcessId(uint threadId, out uint processId)
    {
        lock (_gate)
        {
            if (_processIdsByThreadId.TryGetValue(threadId, out var mapping))
            {
                processId = mapping.ProcessId;
                return true;
            }

            processId = 0;
            return false;
        }
    }

    private void CompactStaleMappings()
    {
        _removeBuffer.Clear();
        var oldestRetainedGeneration = _generation - RetainedSnapshotGenerations;
        foreach (var mapping in _processIdsByThreadId)
        {
            if (mapping.Value.LastSeenGeneration < oldestRetainedGeneration)
            {
                _removeBuffer.Add(mapping.Key);
            }
        }

        for (var index = 0; index < _removeBuffer.Count; index++)
        {
            _processIdsByThreadId.Remove(_removeBuffer[index]);
        }

        _removeBuffer.Clear();
    }

    private readonly record struct ThreadProcessMapping(uint ProcessId, int LastSeenGeneration);
}
