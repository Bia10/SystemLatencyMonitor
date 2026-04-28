using R3;

namespace SystemLatencyMonitor.UI.Reactive;

public sealed class UiRefreshSettings : IDisposable
{
    public const int MinRefreshRateHz = 30;
    public const int MaxRefreshRateHz = 240;

    private static readonly int[] PresetRefreshRatesHz = [30, 60, 75, 90, 120, 144, 165, 240];

    private readonly Subject<int> _updates = new();
    private int _refreshRateHz;

    public UiRefreshSettings(int refreshRateHz = UiDispatcher.DefaultRefreshRateHz)
    {
        _refreshRateHz = ClampRefreshRateHz(refreshRateHz);
    }

    public int RefreshRateHz => _refreshRateHz;

    public string DisplayText => $"UI {RefreshRateHz:N0} Hz";

    public TimeSpan FrameInterval =>
        TimeSpan.FromTicks((long)Math.Round(TimeSpan.TicksPerSecond / (double)_refreshRateHz));

    public Observable<int> Updates => _updates;

    public void CyclePreset()
    {
        SetRefreshRateHz(NextPreset(_refreshRateHz));
    }

    public void SetRefreshRateHz(int refreshRateHz)
    {
        var clamped = ClampRefreshRateHz(refreshRateHz);
        if (clamped == _refreshRateHz)
        {
            return;
        }

        _refreshRateHz = clamped;
        _updates.OnNext(clamped);
    }

    public static int ClampRefreshRateHz(int refreshRateHz) =>
        Math.Clamp(refreshRateHz, MinRefreshRateHz, MaxRefreshRateHz);

    private static int NextPreset(int refreshRateHz)
    {
        for (var index = 0; index < PresetRefreshRatesHz.Length; index++)
        {
            if (PresetRefreshRatesHz[index] > refreshRateHz)
            {
                return PresetRefreshRatesHz[index];
            }
        }

        return PresetRefreshRatesHz[0];
    }

    public void Dispose()
    {
        _updates.OnCompleted();
        _updates.Dispose();
    }
}
