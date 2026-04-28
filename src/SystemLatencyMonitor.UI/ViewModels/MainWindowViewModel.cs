using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using R3;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.Reactive;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Top-level dashboard view model. Subscribes to every public session stream and coalesces
/// per-event sources (latency, interrupt events) into one render-frame snapshot via R3 Chunk so
/// the UI thread sees at most ~60 updates per second regardless of ETW event rate. Aggregator
/// streams (hard faults, diagnosis) arrive pre-windowed and only need to switch onto the UI
/// dispatcher before mutating bound state.
/// </summary>
public sealed partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly UiRefreshSettings _refreshSettings;
    private readonly DiagnosisSummaryTracker _diagnosisSummary;
    private readonly IDisposable _diagnosisSubscription;
    private readonly IDisposable _refreshSettingsSubscription;
    private readonly long _monitoringStartTimestampQpc = Stopwatch.GetTimestamp();

    [ObservableProperty]
    private string _conclusionText = "Monitoring system latency...";

    [ObservableProperty]
    private string _analysisWindowText =
        "Rolling 5 s analysis: waiting for enough telemetry to summarize recent diagnosis activity.";

    [ObservableProperty]
    private string _uiRefreshRateText = $"UI {UiDispatcher.DefaultRefreshRateHz:N0} Hz";

    [ObservableProperty]
    private string _monitoringDurationText = "Time running 00:00:00";

    public MainWindowViewModel(
        UiRefreshSettings refreshSettings,
        Observable<SessionDiagnosis> diagnosis,
        DriverTableViewModel driverTable,
        CpuPanelViewModel cpuPanel,
        ProcessViewModel process,
        LatencyStateViewModel latencyState,
        InterruptStateSectionViewModel interruptState,
        HardFaultStateSectionViewModel hardFaultState,
        DiagnosisSummaryTracker diagnosisSummary
    )
    {
        _refreshSettings = refreshSettings;
        _diagnosisSummary = diagnosisSummary;
        DriverTable = driverTable;
        CpuPanel = cpuPanel;
        Process = process;
        LatencyState = latencyState;
        InterruptState = interruptState;
        HardFaultState = hardFaultState;
        UiRefreshRateText = refreshSettings.DisplayText;

        LatencyState.ActivityObserved += RefreshDiagnosisSummary;
        InterruptState.ActivityObserved += RefreshDiagnosisSummary;
        HardFaultState.ActivityObserved += RefreshDiagnosisSummary;

        _refreshSettingsSubscription = refreshSettings
            .Updates.ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (_, vm) => vm.ApplyRefreshRateChange());

        _diagnosisSubscription = diagnosis
            .ObserveOn(UiDispatcher.SyncContext)
            .Subscribe(this, static (entry, vm) => vm.ApplyDiagnosis(entry));
    }

    public DriverTableViewModel DriverTable { get; }

    public CpuPanelViewModel CpuPanel { get; }

    public ProcessViewModel Process { get; }

    public LatencyStateViewModel LatencyState { get; }

    public InterruptStateSectionViewModel InterruptState { get; }

    public HardFaultStateSectionViewModel HardFaultState { get; }

    public void CycleUiRefreshRate()
    {
        _refreshSettings.CyclePreset();
    }

    private void ApplyRefreshRateChange()
    {
        UiRefreshRateText = _refreshSettings.DisplayText;
    }

    private void ApplyDiagnosis(SessionDiagnosis diagnosis)
    {
        _diagnosisSummary.Add(diagnosis);
        RefreshDiagnosisSummary(Stopwatch.GetTimestamp());
    }

    private void RefreshDiagnosisSummary(long currentTimestampQpc)
    {
        var summary = _diagnosisSummary.CreateSnapshot(
            currentTimestampQpc,
            "System latency is within expected bounds."
        );
        ConclusionText = summary.Message;
        AnalysisWindowText = summary.WindowText;
        MonitoringDurationText = $"Time running {FormatMonitoringDuration(currentTimestampQpc)}";
    }

    private string FormatMonitoringDuration(long currentTimestampQpc)
    {
        var elapsedTicks = Math.Max(0L, currentTimestampQpc - _monitoringStartTimestampQpc);
        var elapsed = TimeSpan.FromSeconds(elapsedTicks / (double)Stopwatch.Frequency);
        return elapsed.ToString(@"hh\:mm\:ss");
    }

    internal static string FormatHardFaultTrendDetailText(double currentStallMs) =>
        HardFaultStateSectionViewModel.FormatTrendDetailText(currentStallMs);

    public void Dispose()
    {
        LatencyState.ActivityObserved -= RefreshDiagnosisSummary;
        InterruptState.ActivityObserved -= RefreshDiagnosisSummary;
        HardFaultState.ActivityObserved -= RefreshDiagnosisSummary;
        _diagnosisSubscription.Dispose();
        _refreshSettingsSubscription.Dispose();
        LatencyState.Dispose();
        InterruptState.Dispose();
        HardFaultState.Dispose();
        DriverTable.Dispose();
        CpuPanel.Dispose();
        Process.Dispose();
    }
}
