namespace SystemLatencyMonitor.Domain;

public readonly record struct DriverInfo(
    string FileName,
    string FullPath,
    string CompanyName,
    string ProductVersion,
    string FileDescription,
    ulong BaseAddress,
    ulong ImageSize
)
{
    public static DriverInfo Unknown =>
        new("unknown", string.Empty, string.Empty, string.Empty, string.Empty, 0UL, 0UL);

    public static DriverInfo Overflow =>
        new(
            "driver-overflow",
            string.Empty,
            string.Empty,
            string.Empty,
            "Driver registry capacity exhausted.",
            0UL,
            0UL
        );

    public ulong EndAddress => BaseAddress + ImageSize;
}
