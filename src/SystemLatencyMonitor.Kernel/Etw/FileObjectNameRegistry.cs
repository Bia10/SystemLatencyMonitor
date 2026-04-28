namespace SystemLatencyMonitor.Kernel.Etw;

internal sealed class FileObjectNameRegistry
{
    private readonly Dictionary<ulong, string> _namesByFileObject = new();

    public void Clear() => _namesByFileObject.Clear();

    public void Track(ulong fileObjectKey, string fileName)
    {
        if (fileObjectKey is 0UL or ulong.MaxValue || string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        _namesByFileObject[fileObjectKey] = fileName;
    }

    public void Remove(ulong fileObjectKey)
    {
        if (fileObjectKey is 0UL or ulong.MaxValue)
        {
            return;
        }

        _namesByFileObject.Remove(fileObjectKey);
    }

    public string? Resolve(ulong fileObjectKey)
    {
        if (fileObjectKey is 0UL or ulong.MaxValue)
        {
            return null;
        }

        return _namesByFileObject.TryGetValue(fileObjectKey, out var fileName) ? fileName : null;
    }
}
