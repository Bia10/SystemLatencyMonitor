namespace SystemLatencyMonitor.Contracts;

public readonly record struct SessionDriverInfo(
    string Name,
    string Description,
    string CompanyName,
    string ProductVersion,
    string FullPath,
    ulong BaseAddress,
    ulong ImageSize
)
{
    public string Identity => string.IsNullOrWhiteSpace(FullPath) ? Name : FullPath;

    public ulong EndAddress => ImageSize == 0 ? BaseAddress : BaseAddress + ImageSize;
}
