using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.App.Tests;

public sealed class UiRefreshSettingsTests
{
    [Test]
    public async Task SetRefreshRateHz_ClampsToSupportedRange()
    {
        using var settings = new UiRefreshSettings();

        settings.SetRefreshRateHz(12);
        await Assert.That(settings.RefreshRateHz).IsEqualTo(UiRefreshSettings.MinRefreshRateHz);
        await Assert.That(settings.FrameInterval.TotalMilliseconds).IsGreaterThan(33D);

        settings.SetRefreshRateHz(300);
        await Assert.That(settings.RefreshRateHz).IsEqualTo(UiRefreshSettings.MaxRefreshRateHz);
        await Assert.That(settings.FrameInterval.TotalMilliseconds).IsLessThan(4.3D);
    }

    [Test]
    public async Task CyclePreset_AdvancesThroughSupportedRefreshTargets()
    {
        using var settings = new UiRefreshSettings();

        settings.CyclePreset();
        await Assert.That(settings.RefreshRateHz).IsEqualTo(75);

        settings.SetRefreshRateHz(144);
        settings.CyclePreset();
        await Assert.That(settings.RefreshRateHz).IsEqualTo(165);

        settings.SetRefreshRateHz(240);
        settings.CyclePreset();
        await Assert.That(settings.RefreshRateHz).IsEqualTo(30);
    }
}
