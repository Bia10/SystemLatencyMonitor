using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.UI.ViewModels;

internal struct InterruptDriverRowStateCore
{
    public InterruptDriverRowStateCore(string driverIdentity)
    {
        DriverIdentity = driverIdentity;
    }

    public string DriverIdentity { get; }

    public string Driver { get; private set; } = string.Empty;

    public string Company { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public string Version { get; private set; } = string.Empty;

    public string ImageRange { get; private set; } = string.Empty;

    public string ImageSizeKb { get; private set; } = string.Empty;

    public string Path { get; private set; } = string.Empty;

    public double SessionPeakMicroseconds { get; private set; }

    public double SessionTotalMicroseconds { get; private set; }

    public long SessionEventCount { get; private set; }

    public long SessionCountBelow250us { get; private set; }

    public long SessionCount250to500us { get; private set; }

    public long SessionCount500to999us { get; private set; }

    public long SessionCount1000usPlus { get; private set; }

    public void ApplyEvent(SessionInterruptEvent sample, DriverMetadataDisplay metadata)
    {
        Driver = metadata.Name;
        Description = metadata.Description;
        Company = metadata.Company;
        Version = metadata.Version;
        ImageRange = metadata.ImageRange;
        ImageSizeKb = metadata.ImageSizeKb;
        Path = metadata.Path;
        SessionPeakMicroseconds = Math.Max(SessionPeakMicroseconds, sample.DurationMicroseconds);
        SessionTotalMicroseconds += sample.DurationMicroseconds;
        SessionEventCount++;
        switch (InterruptBuckets.Classify(sample.DurationMicroseconds))
        {
            case InterruptBucket.Below250Us:
                SessionCountBelow250us++;
                break;
            case InterruptBucket.Between250And500Us:
                SessionCount250to500us++;
                break;
            case InterruptBucket.Between500And999Us:
                SessionCount500to999us++;
                break;
            case InterruptBucket.Above1000Us:
                SessionCount1000usPlus++;
                break;
        }
    }

    internal InterruptRowSnapshot ToSnapshot(double totalSessionDurationMicroseconds)
    {
        var averageMicroseconds = SessionEventCount == 0 ? 0D : SessionTotalMicroseconds / SessionEventCount;
        var percent =
            totalSessionDurationMicroseconds <= 0D
                ? 0D
                : SessionTotalMicroseconds / totalSessionDurationMicroseconds * 100D;

        return new(
            DriverIdentity,
            Driver,
            Description,
            Company,
            Version,
            ImageRange,
            ImageSizeKb,
            Path,
            SessionPeakMicroseconds.ToString("N3"),
            averageMicroseconds.ToString("N3"),
            (SessionTotalMicroseconds / 1000D).ToString("N3"),
            percent.ToString("N2"),
            SessionEventCount,
            SessionCountBelow250us.ToString("N0"),
            SessionCount250to500us.ToString("N0"),
            SessionCount500to999us.ToString("N0"),
            SessionCount1000usPlus.ToString("N0"),
            SessionCountBelow250us,
            SessionCount250to500us,
            SessionCount500to999us,
            SessionCount1000usPlus
        );
    }
}

internal struct DpcDriverRowState
{
    private InterruptDriverRowStateCore _core;

    public DpcDriverRowState(string driverIdentity)
    {
        _core = new InterruptDriverRowStateCore(driverIdentity);
    }

    public string DriverIdentity => _core.DriverIdentity;

    public double SessionPeakMicroseconds => _core.SessionPeakMicroseconds;

    public double SessionTotalMicroseconds => _core.SessionTotalMicroseconds;

    public long SessionEventCount => _core.SessionEventCount;

    public void ApplyEvent(SessionInterruptEvent sample, DriverMetadataDisplay metadata) =>
        _core.ApplyEvent(sample, metadata);

    internal InterruptRowSnapshot ToSnapshot(double totalSessionDurationMicroseconds) =>
        _core.ToSnapshot(totalSessionDurationMicroseconds);

    public DpcRowViewModel ToRowViewModel(double totalSessionDurationMicroseconds)
    {
        var row = new DpcRowViewModel();
        row.Apply(ToSnapshot(totalSessionDurationMicroseconds));
        return row;
    }
}

internal struct IsrDriverRowState
{
    private InterruptDriverRowStateCore _core;

    public IsrDriverRowState(string driverIdentity)
    {
        _core = new InterruptDriverRowStateCore(driverIdentity);
    }

    public string DriverIdentity => _core.DriverIdentity;

    public double SessionPeakMicroseconds => _core.SessionPeakMicroseconds;

    public double SessionTotalMicroseconds => _core.SessionTotalMicroseconds;

    public long SessionEventCount => _core.SessionEventCount;

    public void ApplyEvent(SessionInterruptEvent sample, DriverMetadataDisplay metadata) =>
        _core.ApplyEvent(sample, metadata);

    internal InterruptRowSnapshot ToSnapshot(double totalSessionDurationMicroseconds) =>
        _core.ToSnapshot(totalSessionDurationMicroseconds);

    public IsrRowViewModel ToRowViewModel(double totalSessionDurationMicroseconds)
    {
        var row = new IsrRowViewModel();
        row.Apply(ToSnapshot(totalSessionDurationMicroseconds));
        return row;
    }
}
