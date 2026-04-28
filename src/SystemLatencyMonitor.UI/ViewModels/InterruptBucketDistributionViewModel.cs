namespace SystemLatencyMonitor.UI.ViewModels;

public sealed class InterruptBucketDistributionViewModel
{
    public InterruptBucketDistributionViewModel(string label, long count, double sharePercent)
    {
        Label = label;
        Count = count;
        SharePercent = sharePercent;
    }

    public string Label { get; }

    public long Count { get; }

    public double SharePercent { get; }

    public string CountText => $"{Count:N0} events ({SharePercent:N2}%)";
}
