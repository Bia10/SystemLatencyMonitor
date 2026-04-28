using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

public abstract class InterruptRowViewModelBase<TSnapshot> : ViewModelBase
{
    public string DriverIdentity { get; private set; } = string.Empty;

    private string _driver = string.Empty;
    private string _driverDescription = string.Empty;
    private string _company = string.Empty;
    private string _version = string.Empty;
    private string _imageRange = string.Empty;
    private string _imageSizeKb = string.Empty;
    private string _path = string.Empty;
    private string _peakUs = string.Empty;
    private string _averageUs = string.Empty;
    private string _totalMs = string.Empty;
    private string _totalPercent = string.Empty;
    private long _count;
    private string _countBelow250us = string.Empty;
    private string _count250to500us = string.Empty;
    private string _count500to999us = string.Empty;
    private string _count1000usPlus = string.Empty;

    internal long CountBelow250usValue { get; private set; }

    internal long Count250to500usValue { get; private set; }

    internal long Count500to999usValue { get; private set; }

    internal long Count1000usPlusValue { get; private set; }

    public string Driver
    {
        get => _driver;
        private set => SetProperty(ref _driver, value);
    }

    public string DriverDescription
    {
        get => _driverDescription;
        private set => SetProperty(ref _driverDescription, value);
    }

    public string Company
    {
        get => _company;
        private set => SetProperty(ref _company, value);
    }

    public string Version
    {
        get => _version;
        private set => SetProperty(ref _version, value);
    }

    public string ImageRange
    {
        get => _imageRange;
        private set => SetProperty(ref _imageRange, value);
    }

    public string ImageSizeKb
    {
        get => _imageSizeKb;
        private set => SetProperty(ref _imageSizeKb, value);
    }

    public string Path
    {
        get => _path;
        private set => SetProperty(ref _path, value);
    }

    public string PeakUs
    {
        get => _peakUs;
        private set => SetProperty(ref _peakUs, value);
    }

    public string AverageUs
    {
        get => _averageUs;
        private set => SetProperty(ref _averageUs, value);
    }

    public string TotalMs
    {
        get => _totalMs;
        private set => SetProperty(ref _totalMs, value);
    }

    public string TotalPercent
    {
        get => _totalPercent;
        private set => SetProperty(ref _totalPercent, value);
    }

    public long Count
    {
        get => _count;
        private set => SetProperty(ref _count, value);
    }

    public string CountBelow250us
    {
        get => _countBelow250us;
        private set => SetProperty(ref _countBelow250us, value);
    }

    public string Count250to500us
    {
        get => _count250to500us;
        private set => SetProperty(ref _count250to500us, value);
    }

    public string Count500to999us
    {
        get => _count500to999us;
        private set => SetProperty(ref _count500to999us, value);
    }

    public string Count1000usPlus
    {
        get => _count1000usPlus;
        private set => SetProperty(ref _count1000usPlus, value);
    }

    protected void ApplySnapshot(InterruptRowSnapshot snapshot)
    {
        DriverIdentity = snapshot.DriverIdentity;
        Driver = snapshot.Driver;
        DriverDescription = snapshot.DriverDescription;
        Company = snapshot.Company;
        Version = snapshot.Version;
        ImageRange = snapshot.ImageRange;
        ImageSizeKb = snapshot.ImageSizeKb;
        Path = snapshot.Path;
        PeakUs = snapshot.PeakUs;
        AverageUs = snapshot.AverageUs;
        TotalMs = snapshot.TotalMs;
        TotalPercent = snapshot.TotalPercent;
        Count = snapshot.Count;
        CountBelow250us = snapshot.CountBelow250us;
        Count250to500us = snapshot.Count250to500us;
        Count500to999us = snapshot.Count500to999us;
        Count1000usPlus = snapshot.Count1000usPlus;
        CountBelow250usValue = snapshot.CountBelow250usValue;
        Count250to500usValue = snapshot.Count250to500usValue;
        Count500to999usValue = snapshot.Count500to999usValue;
        Count1000usPlusValue = snapshot.Count1000usPlusValue;
    }
}

public sealed class DpcRowViewModel : InterruptRowViewModelBase<InterruptRowSnapshot>
{
    internal void Apply(InterruptRowSnapshot snapshot) => ApplySnapshot(snapshot);
}

public sealed class IsrRowViewModel : InterruptRowViewModelBase<InterruptRowSnapshot>
{
    internal void Apply(InterruptRowSnapshot snapshot) => ApplySnapshot(snapshot);
}

public sealed class InterruptEventRowViewModel
{
    private string _kind = string.Empty;
    private string _driver = string.Empty;
    private string _cpu = string.Empty;
    private string _durationUs = string.Empty;
    private string _routineAddress = string.Empty;
    private string _timestampQpc = string.Empty;

    public long SequenceId { get; private set; }

    public string Kind
    {
        get => _kind;
        private set => _kind = value;
    }

    public string Driver
    {
        get => _driver;
        private set => _driver = value;
    }

    public string Cpu
    {
        get => _cpu;
        private set => _cpu = value;
    }

    public string DurationUs
    {
        get => _durationUs;
        private set => _durationUs = value;
    }

    public string RoutineAddress
    {
        get => _routineAddress;
        private set => _routineAddress = value;
    }

    public string TimestampQpc
    {
        get => _timestampQpc;
        private set => _timestampQpc = value;
    }

    internal SessionInterruptEvent Sample { get; private set; }

    internal SessionDriverInfo DriverInfo { get; private set; }

    internal void Apply(RecentInterruptEventSnapshot snapshot)
    {
        SequenceId = snapshot.SequenceId;
        Kind = snapshot.Kind;
        Driver = snapshot.Driver;
        Cpu = snapshot.Cpu;
        DurationUs = snapshot.DurationUs;
        RoutineAddress = snapshot.RoutineAddress;
        TimestampQpc = snapshot.TimestampQpc;
        Sample = snapshot.Sample;
        DriverInfo = snapshot.DriverInfo;
    }

    internal PinnedInterruptEvent ToPinnedEvent() => new(SequenceId, Kind, Driver, Sample, DriverInfo);
}
