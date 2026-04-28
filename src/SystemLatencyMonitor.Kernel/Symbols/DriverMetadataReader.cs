using System.Diagnostics;
using System.IO;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Kernel.Symbols;

internal static class DriverMetadataReader
{
    internal static DriverInfo CreateDriverInfo(
        ReadOnlySpan<char> fileName,
        ReadOnlySpan<char> rawPath,
        ulong baseAddress,
        ulong size
    )
    {
        var fullPath = NormalizeDriverPath(rawPath);
        TryReadVersionInfo(fullPath, out var companyName, out var productVersion, out var description);

        return new DriverInfo(
            fileName.IsEmpty ? "unknown" : new string(fileName),
            fullPath,
            companyName,
            productVersion,
            description,
            baseAddress,
            size
        );
    }

    internal static string NormalizeDriverPath(ReadOnlySpan<char> rawPath)
    {
        if (rawPath.IsEmpty)
        {
            return string.Empty;
        }

        var path = rawPath.ToString();
        if (path.StartsWith(@"\??\", StringComparison.OrdinalIgnoreCase))
        {
            return path[4..];
        }

        if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
        {
            var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return Path.Join(windowsDirectory, path[@"\SystemRoot\".Length..]);
        }

        return path;
    }

    internal static void TryReadVersionInfo(
        string fullPath,
        out string companyName,
        out string productVersion,
        out string description
    )
    {
        companyName = string.Empty;
        productVersion = string.Empty;
        description = string.Empty;

        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
        {
            return;
        }

        try
        {
            var versionInfo = FileVersionInfo.GetVersionInfo(fullPath);
            companyName = versionInfo.CompanyName ?? string.Empty;
            productVersion = versionInfo.ProductVersion ?? versionInfo.FileVersion ?? string.Empty;
            description = versionInfo.FileDescription ?? string.Empty;
        }
        catch
        {
            companyName = string.Empty;
            productVersion = string.Empty;
            description = string.Empty;
        }
    }
}
