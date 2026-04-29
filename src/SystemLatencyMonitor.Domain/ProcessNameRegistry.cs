namespace SystemLatencyMonitor.Domain;

public sealed class ProcessNameRegistry : IProcessNameRegistry
{
    public const int Capacity = 1024;
    public const int OverflowIndex = Capacity;
    private const string OverflowName = "process-overflow";
    private readonly object _gate = new();
    private readonly string[] _names = new string[Capacity + 1];
    private readonly Dictionary<string, int> _nameToIndex = new(StringComparer.Ordinal);
    private int _count;

    public ProcessNameRegistry()
    {
        _names[OverflowIndex] = OverflowName;
    }

    public int Register(ReadOnlySpan<char> processName)
    {
        lock (_gate)
        {
            var normalizedProcessName = new string(processName);
            if (_nameToIndex.TryGetValue(normalizedProcessName, out var existingIndex))
            {
                return existingIndex;
            }

            if (_count >= Capacity)
            {
                return OverflowIndex;
            }

            _names[_count] = normalizedProcessName;
            _nameToIndex[normalizedProcessName] = _count;
            return _count++;
        }
    }

    public string GetNameString(int index)
    {
        lock (_gate)
        {
            if (index == OverflowIndex)
            {
                return _names[OverflowIndex];
            }

            return index >= 0 && index < _count ? _names[index] : "unknown";
        }
    }
}
