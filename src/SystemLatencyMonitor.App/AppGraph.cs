using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Kernel.SystemInfo;
using SystemLatencyMonitor.UI.Reactive;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App;

internal sealed class AppGraph : IAsyncDisposable
{
    public AppGraph(
        SystemLatencyMonitor.Contracts.ILatencySessionService sessionService,
        MainWindowViewModel mainVm,
        SystemInfo systemInfo,
        UiRefreshSettings uiRefreshSettings
    )
    {
        SessionService = sessionService;
        MainVm = mainVm;
        SystemInfo = systemInfo;
        UiRefreshSettings = uiRefreshSettings;
    }

    public SystemLatencyMonitor.Contracts.ILatencySessionService SessionService { get; }

    public MainWindowViewModel MainVm { get; }

    public SystemInfo SystemInfo { get; }

    private UiRefreshSettings UiRefreshSettings { get; }

    public async ValueTask DisposeAsync()
    {
        MainVm.Dispose();
        await SessionService.DisposeAsync().ConfigureAwait(false);
        UiRefreshSettings.Dispose();
    }
}
