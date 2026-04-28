using SystemLatencyMonitor.Contracts;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class ProcessRowState
{
    private RecentFaultWindow _recentFaultWindows;
    private int _currentWindowSlotIndex = -1;
    private long _recentFaultCountTotal;
    private double _windowSeconds;

    public ProcessRowState(int pid, string fileName)
    {
        Pid = pid;
        FileName = fileName;
    }

    public string FileName { get; private set; }

    public string? LatestFileName { get; private set; }

    public int Pid { get; }

    public long SessionHardFaultCount { get; private set; }

    public double RecentFaultsPerSecond { get; private set; }

    public double SessionTotalStallMilliseconds { get; private set; }

    public double AverageStallMilliseconds { get; private set; }

    public double PeakStallMilliseconds { get; private set; }

    public double CurrentStallSharePercent { get; private set; }

    public double CurrentWindowOverheadPercent { get; private set; }

    public double SessionOverheadPercent { get; private set; }

    public ulong SessionReadBytes { get; private set; }

    public ulong WorkingSetBytes { get; private set; }

    public ulong PrivateBytes { get; private set; }

    public ulong PagefileBytes { get; private set; }

    public bool AdvanceWindow()
    {
        var previousRecentFaultsPerSecond = QuantizeForDisplay(RecentFaultsPerSecond, 2);

        if (_windowSeconds <= 0D)
        {
            _currentWindowSlotIndex = -1;
            return false;
        }

        var wasFull = _recentFaultWindows.IsFull;
        _currentWindowSlotIndex = _recentFaultWindows.OpenNextWindow(out var overwrittenCount);
        if (wasFull)
        {
            _recentFaultCountTotal -= overwrittenCount;
        }

        UpdateRecentFaultRate();
        return previousRecentFaultsPerSecond != QuantizeForDisplay(RecentFaultsPerSecond, 2);
    }

    public bool ApplyWindow(SessionProcessHardFaultSample sample, string fileName)
    {
        FileName = fileName;
        if (!string.IsNullOrWhiteSpace(sample.LatestFileName))
        {
            LatestFileName = sample.LatestFileName;
        }

        SessionHardFaultCount += sample.HardFaultCount;
        SessionTotalStallMilliseconds += sample.TotalStallMilliseconds;
        AverageStallMilliseconds =
            SessionHardFaultCount == 0 ? 0D : SessionTotalStallMilliseconds / SessionHardFaultCount;
        PeakStallMilliseconds = Math.Max(PeakStallMilliseconds, sample.PeakStallMilliseconds);

        var derivedWindowSeconds =
            sample.HardFaultCount > 0 && sample.FaultsPerSecond > 0D
                ? sample.HardFaultCount / sample.FaultsPerSecond
                : 0D;
        if (derivedWindowSeconds > 0D)
        {
            _windowSeconds = derivedWindowSeconds;
        }

        if (_currentWindowSlotIndex < 0)
        {
            AdvanceWindow();
        }

        if (_currentWindowSlotIndex >= 0)
        {
            var priorWindowCount = _recentFaultWindows.Replace(_currentWindowSlotIndex, sample.HardFaultCount);
            _recentFaultCountTotal += sample.HardFaultCount - priorWindowCount;
            UpdateRecentFaultRate();
        }
        else
        {
            RecentFaultsPerSecond = sample.FaultsPerSecond;
        }

        CurrentStallSharePercent = sample.StallSharePercent;
        CurrentWindowOverheadPercent = sample.WindowOverheadPercent;
        SessionReadBytes += sample.ReadBytes;
        WorkingSetBytes = sample.WorkingSetBytes;
        PrivateBytes = sample.PrivateBytes;
        PagefileBytes = sample.PagefileUsageBytes;
        return true;
    }

    public bool UpdateSessionOverhead(double sessionElapsedMilliseconds)
    {
        var previousSessionOverheadPercent = QuantizeForDisplay(SessionOverheadPercent, 3);
        SessionOverheadPercent =
            sessionElapsedMilliseconds <= 0D ? 0D : SessionTotalStallMilliseconds / sessionElapsedMilliseconds * 100D;

        return previousSessionOverheadPercent != QuantizeForDisplay(SessionOverheadPercent, 3);
    }

    private void UpdateRecentFaultRate()
    {
        RecentFaultsPerSecond =
            _windowSeconds <= 0D || _recentFaultWindows.Count == 0
                ? 0D
                : _recentFaultCountTotal / (_recentFaultWindows.Count * _windowSeconds);
    }

    private static double QuantizeForDisplay(double value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}

internal unsafe struct RecentFaultWindow
{
    public const int WindowCount = 8;

    private fixed long _counts[WindowCount];
    private int _count;
    private int _writeIndex;

    public int Count => _count;

    public bool IsFull => _count == WindowCount;

    public int OpenNextWindow(out long overwrittenCount)
    {
        overwrittenCount = Read(_writeIndex);
        if (_count < WindowCount)
        {
            _count++;
        }

        Write(_writeIndex, 0L);
        var slot = _writeIndex;
        _writeIndex = (_writeIndex + 1) % WindowCount;
        return slot;
    }

    public long Replace(int slot, long value)
    {
        var previous = Read(slot);
        Write(slot, value);
        return previous;
    }

    private long Read(int slot)
    {
        fixed (long* counts = _counts)
        {
            return counts[slot];
        }
    }

    private void Write(int slot, long value)
    {
        fixed (long* counts = _counts)
        {
            counts[slot] = value;
        }
    }
}
