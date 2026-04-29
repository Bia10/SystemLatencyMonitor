namespace SystemLatencyMonitor.Domain;

internal sealed class DriverInfoNormalizer
{
    private readonly Dictionary<string, string> _metadataPool = new(StringComparer.Ordinal);

    public DriverInfo Normalize(DriverInfo driverInfo)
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
