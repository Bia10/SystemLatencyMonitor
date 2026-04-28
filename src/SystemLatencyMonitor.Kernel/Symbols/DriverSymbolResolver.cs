using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Etw;

namespace SystemLatencyMonitor.Kernel.Symbols;

public sealed unsafe partial class DriverSymbolResolver : IDriverAddressResolver
{
    private const int MaxDrivers = 256;
    private const ulong DefaultLastDriverSize = 16UL * 1024 * 1024;

    private readonly DriverRange[] _ranges = new DriverRange[MaxDrivers];
    private readonly DriverRegistry _registry;
    private readonly long _qpcFrequency;
    private int _count;

    public DriverSymbolResolver(DriverRegistry registry)
    {
        _registry = registry;
        NativeEtw.QueryPerformanceFrequency(out _qpcFrequency);
        Refresh();
    }

    public int Resolve(ulong address)
    {
        for (int index = 0; index < _count; index++)
        {
            ref readonly var range = ref _ranges[index];
            if (address >= range.BaseAddress && address < range.BaseAddress + range.Size)
            {
                return range.DriverIndex;
            }
        }

        return -1;
    }

    public double QpcToMicroseconds(uint qpcTicks) => _qpcFrequency <= 0 ? 0D : qpcTicks * 1_000_000D / _qpcFrequency;

    public double QpcToMicroseconds(long qpcTicks) => _qpcFrequency <= 0 ? 0D : qpcTicks * 1_000_000D / _qpcFrequency;

    [SkipLocalsInit]
    public void Refresh()
    {
        _count = 0;

        _ = EnumDeviceDrivers(null, 0, out var needed);
        var count = (int)(needed / (uint)nint.Size);
        if (count <= 0)
        {
            return;
        }

        nint[]? heap = null;
        Span<nint> bases =
            count <= MaxDrivers ? stackalloc nint[count] : (heap = ArrayPool<nint>.Shared.Rent(count)).AsSpan(0, count);

        try
        {
            fixed (nint* imageBase = bases)
            {
                if (!EnumDeviceDrivers(imageBase, (uint)(count * nint.Size), out needed))
                {
                    return;
                }
            }

            bases.Sort();
            Span<char> nameBuffer = stackalloc char[512];

            for (int index = 0; index < count && _count < _ranges.Length; index++)
            {
                fixed (char* path = nameBuffer)
                {
                    var length = GetDeviceDriverFileName(bases[index], path, nameBuffer.Length);
                    if (length <= 0)
                    {
                        continue;
                    }

                    var fullPath = nameBuffer[..length];
                    var lastSlash = fullPath.LastIndexOf('\\');
                    var fileName = lastSlash >= 0 ? fullPath[(lastSlash + 1)..] : fullPath;
                    var baseAddress = (ulong)bases[index];
                    var nextBase = index + 1 < count ? (ulong)bases[index + 1] : baseAddress + DefaultLastDriverSize;
                    var size = nextBase > baseAddress ? nextBase - baseAddress : DefaultLastDriverSize;
                    var driverIndex = _registry.Register(
                        DriverMetadataReader.CreateDriverInfo(fileName, fullPath, baseAddress, size)
                    );
                    _ranges[_count++] = new DriverRange(baseAddress, size, driverIndex);
                }
            }
        }
        finally
        {
            if (heap is not null)
            {
                ArrayPool<nint>.Shared.Return(heap);
            }
        }
    }

    [LibraryImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDeviceDrivers(nint* imageBase, uint cb, out uint bytesNeeded);

    [LibraryImport(
        "psapi.dll",
        EntryPoint = "GetDeviceDriverFileNameW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial int GetDeviceDriverFileName(nint imageBase, char* fileName, int size);
}

internal readonly record struct DriverRange(ulong BaseAddress, ulong Size, int DriverIndex);
