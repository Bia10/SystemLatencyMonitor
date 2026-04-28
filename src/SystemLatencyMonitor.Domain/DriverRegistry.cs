namespace SystemLatencyMonitor.Domain;

public sealed class DriverRegistry : IDriverRegistry
{
    public const int MaxDrivers = 256;
    public const int OverflowIndex = MaxDrivers;
    private readonly object _gate = new();
    private readonly DriverInfo[] _drivers = new DriverInfo[MaxDrivers + 1];
    private readonly Dictionary<string, int> _fileNameToIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _metadataPool = new(StringComparer.Ordinal);
    private int _count;

    public DriverRegistry()
    {
        _drivers[OverflowIndex] = DriverInfo.Overflow;
    }

    public int Register(ReadOnlySpan<char> fileName) =>
        Register(
            new DriverInfo(new string(fileName), string.Empty, string.Empty, string.Empty, string.Empty, 0UL, 0UL)
        );

    public int Register(DriverInfo driverInfo)
    {
        lock (_gate)
        {
            var normalized = Normalize(driverInfo);

            if (_fileNameToIndex.TryGetValue(normalized.FileName, out var existingIndex))
            {
                return MergeExisting(existingIndex, normalized);
            }

            var fullPathMatchIndex = FindFullPathMatchIndex(normalized.FullPath);
            if (fullPathMatchIndex >= 0)
            {
                return MergeExisting(fullPathMatchIndex, normalized);
            }

            if (_count >= MaxDrivers)
            {
                return OverflowIndex;
            }

            _drivers[_count] = normalized;
            _fileNameToIndex[normalized.FileName] = _count;
            return _count++;
        }
    }

    public ReadOnlySpan<char> GetName(int index) => GetInfo(index).FileName.AsSpan();

    public string GetNameString(int index) => GetInfo(index).FileName;

    public DriverInfo GetInfo(int index)
    {
        lock (_gate)
        {
            if (index == OverflowIndex)
            {
                return _drivers[OverflowIndex];
            }

            return index >= 0 && index < _count ? _drivers[index] : DriverInfo.Unknown;
        }
    }

    private DriverInfo Normalize(DriverInfo driverInfo)
    {
        var fileName = string.IsNullOrWhiteSpace(driverInfo.FileName)
            ? ExtractFileName(driverInfo.FullPath)
            : driverInfo.FileName;

        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = "unknown";
        }

        return driverInfo with
        {
            FileName = fileName,
            CompanyName = DeduplicateMetadata(driverInfo.CompanyName),
            ProductVersion = DeduplicateMetadata(driverInfo.ProductVersion),
            FileDescription = DeduplicateMetadata(driverInfo.FileDescription),
        };
    }

    private string DeduplicateMetadata(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        if (_metadataPool.TryGetValue(value, out var existing))
        {
            return existing;
        }

        _metadataPool[value] = value;
        return value;
    }

    private int MergeExisting(int index, DriverInfo incoming)
    {
        var existing = _drivers[index];
        var merged = Merge(existing, incoming);
        _drivers[index] = merged;
        UpdateFileNameIndex(index, existing.FileName, merged.FileName);
        return index;
    }

    private int FindFullPathMatchIndex(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return -1;
        }

        for (var index = 0; index < _count; index++)
        {
            if (
                !string.IsNullOrWhiteSpace(_drivers[index].FullPath)
                && string.Equals(_drivers[index].FullPath, fullPath, StringComparison.OrdinalIgnoreCase)
            )
            {
                return index;
            }
        }

        return -1;
    }

    private void UpdateFileNameIndex(int index, string previousFileName, string currentFileName)
    {
        if (
            !string.IsNullOrWhiteSpace(previousFileName)
            && !string.Equals(previousFileName, currentFileName, StringComparison.OrdinalIgnoreCase)
        )
        {
            _fileNameToIndex.Remove(previousFileName);
        }

        _fileNameToIndex[currentFileName] = index;
    }

    private static DriverInfo Merge(DriverInfo existing, DriverInfo incoming) =>
        new(
            Prefer(incoming.FileName, existing.FileName, fallbackOverride: "unknown"),
            Prefer(incoming.FullPath, existing.FullPath),
            Prefer(incoming.CompanyName, existing.CompanyName),
            Prefer(incoming.ProductVersion, existing.ProductVersion),
            Prefer(incoming.FileDescription, existing.FileDescription),
            incoming.BaseAddress != 0 ? incoming.BaseAddress : existing.BaseAddress,
            incoming.ImageSize != 0 ? incoming.ImageSize : existing.ImageSize
        );

    private static string Prefer(string candidate, string fallback, string? fallbackOverride = null) =>
        !string.IsNullOrWhiteSpace(candidate) ? candidate
        : !string.IsNullOrWhiteSpace(fallback) ? fallback
        : fallbackOverride ?? string.Empty;

    private static string ExtractFileName(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return string.Empty;
        }

        var lastSlash = fullPath.LastIndexOf('\\');
        return lastSlash >= 0 ? fullPath[(lastSlash + 1)..] : fullPath;
    }
}
