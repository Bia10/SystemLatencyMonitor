using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SystemLatencyMonitor.Kernel.PageFaults;

[SupportedOSPlatform("windows")]
internal sealed partial class MappedFilePathResolver
{
    private const uint ProcessQueryInformation = 0x0400;

    private readonly Dictionary<string, string> _dosDevicesByTarget = BuildDosDeviceMap();

    public unsafe string? Resolve(uint processId, ulong virtualAddress)
    {
        if (processId is 0U or uint.MaxValue || virtualAddress == 0UL || virtualAddress > (ulong)nint.MaxValue)
        {
            return null;
        }

        var processHandle = OpenProcess(ProcessQueryInformation, false, processId);
        if (processHandle == 0)
        {
            return null;
        }

        try
        {
            Span<char> buffer = stackalloc char[1024];
            fixed (char* path = buffer)
            {
                var length = (int)GetMappedFileName(processHandle, (nint)virtualAddress, path, buffer.Length);
                if (length <= 0 || length >= buffer.Length)
                {
                    return null;
                }

                return NormalizePath(buffer[..length]);
            }
        }
        finally
        {
            _ = Etw.NativeEtw.CloseHandle(processHandle);
        }
    }

    private string NormalizePath(ReadOnlySpan<char> path)
    {
        foreach (var mapping in _dosDevicesByTarget)
        {
            if (!path.StartsWith(mapping.Key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var suffix = path[mapping.Key.Length..];
            if (!suffix.IsEmpty && suffix[0] != '\\')
            {
                continue;
            }

            return string.Concat(mapping.Value, suffix);
        }

        return new string(path);
    }

    private static unsafe Dictionary<string, string> BuildDosDeviceMap()
    {
        var mappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Span<char> deviceName = stackalloc char[2];
        Span<char> targetBuffer = stackalloc char[512];
        deviceName[1] = ':';

        for (var drive = 'A'; drive <= 'Z'; drive++)
        {
            deviceName[0] = drive;

            fixed (char* device = deviceName)
            fixed (char* target = targetBuffer)
            {
                var length = (int)QueryDosDevice(device, target, targetBuffer.Length);
                if (length <= 0)
                {
                    continue;
                }
            }

            var nullIndex = targetBuffer.IndexOf('\0');
            var targetPath = nullIndex >= 0 ? targetBuffer[..nullIndex] : targetBuffer;
            if (targetPath.IsEmpty)
            {
                continue;
            }

            mappings[new string(targetPath)] = new string(deviceName);
        }

        return mappings;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(
        uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        uint processId
    );

    [LibraryImport("kernel32.dll", EntryPoint = "K32GetMappedFileNameW", SetLastError = true)]
    private static unsafe partial uint GetMappedFileName(nint processHandle, nint address, char* fileName, int size);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", SetLastError = true)]
    private static unsafe partial uint QueryDosDevice(char* deviceName, char* targetPath, int maxChars);
}
