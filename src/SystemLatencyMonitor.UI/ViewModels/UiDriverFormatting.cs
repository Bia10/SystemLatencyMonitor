using System.Runtime.CompilerServices;
using Bia.ValueBuffers;
using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Shared span-based formatting helpers for driver metadata and numeric UI display values.
/// All methods are pure and allocation-free on their hot path except for the final string
/// materialization, which is unavoidable when producing bound UI properties.
/// </summary>
internal static class UiDriverFormatting
{
    /// <summary>Returns <paramref name="value"/> or <c>"-"</c> when it is null, empty, or whitespace.</summary>
    internal static string FormatGridValue(string value) => string.IsNullOrWhiteSpace(value) ? "-" : value;

    /// <summary>
    /// Returns a hex address-range string such as <c>"0x10000-0x1FFFF"</c>,
    /// or <c>"-"</c> if the driver has no image base or image size.
    /// Uses a stack buffer to avoid intermediate interpolated-string allocations.
    /// </summary>
    [SkipLocalsInit]
    internal static string FormatImageRange(SessionDriverInfo driverInfo)
    {
        if (driverInfo.BaseAddress == 0 || driverInfo.ImageSize == 0)
        {
            return "-";
        }

        Span<char> buffer = stackalloc char[48];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.AppendHex(driverInfo.BaseAddress, "0x".AsSpan());
            builder.Append("-");
            builder.AppendHex(driverInfo.EndAddress, "0x".AsSpan());
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    /// <summary>Returns the driver image size formatted as KB with one decimal, or <c>"-"</c> if unknown.</summary>
    internal static string FormatImageSizeKb(SessionDriverInfo driverInfo) =>
        driverInfo.ImageSize == 0 ? "-" : (driverInfo.ImageSize / 1024D).ToString("N1");

    /// <summary>
    /// Formats a single 64-bit address as a hex string with a <c>"0x"</c> prefix,
    /// e.g. <c>"0xFFFFF80012345678"</c>.
    /// Uses a stack buffer to avoid intermediate interpolated-string allocations.
    /// </summary>
    [SkipLocalsInit]
    internal static string FormatHexAddress(ulong address)
    {
        Span<char> buffer = stackalloc char[24];
        var builder = new ValueStringBuilder(buffer);
        try
        {
            builder.AppendHex(address, "0x".AsSpan());
            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    /// <summary>Returns the given byte count formatted as megabytes with two decimal places.</summary>
    internal static string FormatMegabytes(ulong bytes) => (bytes / (1024D * 1024D)).ToString("N2");
}
