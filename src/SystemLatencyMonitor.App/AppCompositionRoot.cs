using Microsoft.Extensions.Logging;
using R3;
using SystemLatencyMonitor.Analysis.Aggregators;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.Analysis.Diagnosis.Rules;
using SystemLatencyMonitor.App.Services;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.Kernel.Etw;
using SystemLatencyMonitor.Kernel.Latency;
using SystemLatencyMonitor.Kernel.PageFaults;
using SystemLatencyMonitor.Kernel.Symbols;
using SystemLatencyMonitor.Kernel.SystemInfo;
using SystemLatencyMonitor.UI.Reactive;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App;

internal static class AppCompositionRoot
{
    internal static AppGraph Build(ILoggerFactory? loggerFactory = null)
    {
        loggerFactory ??= Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;

        var liveAggregationWindow = AppDefaults.LiveAggregationWindow;
        var processSnapshotInterval = AppDefaults.ProcessSnapshotInterval;
        var uiRefreshSettings = new UiRefreshSettings();

        var driverRegistry = new DriverRegistry();
        var processRegistry = new ProcessNameRegistry();
        var threadProcessRegistry = new ThreadProcessRegistry();
        var symbolResolver = new DriverSymbolResolver(driverRegistry);
        var etwSession = new KernelEtwSession(threadProcessRegistry, loggerFactory.CreateLogger<KernelEtwSession>());
        var latencySampler = new InterruptLatencySampler(etwSession.IsrEvents);
        var dpcAggregator = new DpcAggregator(etwSession.DpcEvents, symbolResolver, liveAggregationWindow);
        var isrAggregator = new IsrAggregator(etwSession.IsrEvents, symbolResolver, liveAggregationWindow);
        var interruptEventAggregator = new InterruptEventAggregator(
            etwSession.DpcEvents,
            etwSession.IsrEvents,
            symbolResolver
        );
        var processSnapshotCollector = new ProcessSnapshotCollector(
            processRegistry,
            processSnapshotInterval,
            threadProcessRegistry
        );
        var hardFaultAggregator = new HardFaultAggregator(
            etwSession.HardFaultEvents,
            processSnapshotCollector,
            liveAggregationWindow
        );
        var softFaultAggregator = new SoftFaultAggregator(
            etwSession.SoftPageFaultEvents,
            processSnapshotCollector,
            liveAggregationWindow
        );
        var systemInfo = SystemInfoReader.Read();
        var diagnosisThresholds = new DiagnosisThresholds();
        IReadOnlyList<IDiagnosisRule> diagnosisRules =
        [
            new HighLatencyRule(diagnosisThresholds),
            new HighDpcDurationRule(diagnosisThresholds),
        ];
        var diagnosisEvaluator = new DiagnosisEvaluator(diagnosisRules);
        var diagnosisFormatter = new DiagnosisMessageFormatter(driverRegistry);
        var runtime = new LiveLatencySessionRuntime(
            etwSession,
            processSnapshotCollector,
            latencySampler,
            dpcAggregator,
            isrAggregator,
            interruptEventAggregator,
            hardFaultAggregator,
            softFaultAggregator,
            new NoGcSessionMemoryPolicy()
        );
        var diagnosisStream = Observable.Merge(
            DiagnosisStreams.From(
                diagnosisEvaluator,
                runtime.InterruptLatency,
                static sample => DiagnosisInput.ForLatency(sample)
            ),
            DiagnosisStreams.From(
                diagnosisEvaluator,
                runtime.DpcSamples,
                static samples => DiagnosisInput.ForDpc(samples)
            )
        );
        var diagnosisMonitor = new DiagnosisMonitor(diagnosisStream);

        var sessionService = new LatencySessionService(
            runtime,
            diagnosisMonitor,
            diagnosisFormatter,
            driverRegistry,
            processRegistry,
            loggerFactory
        );

        var driverTableVm = new DriverTableViewModel(
            sessionService,
            uiRefreshSettings,
            new InterruptStateProjector(),
            new DriverSelectionCoordinator()
        );
        var cpuPanelVm = new CpuPanelViewModel(
            sessionService,
            uiRefreshSettings,
            new CpuPanelProjector(Environment.ProcessorCount)
        );
        var processVm = new ProcessViewModel(sessionService);
        var latencyStateVm = new LatencyStateViewModel(sessionService.InterruptLatency, uiRefreshSettings);
        var interruptStateVm = new InterruptStateSectionViewModel(
            sessionService.InterruptEvents,
            uiRefreshSettings,
            new DashboardStateProjector()
        );
        var hardFaultStateVm = new HardFaultStateSectionViewModel(
            sessionService.HardFaults,
            new DashboardStateProjector()
        );
        var mainVm = new MainWindowViewModel(
            uiRefreshSettings,
            sessionService.Diagnosis,
            driverTableVm,
            cpuPanelVm,
            processVm,
            latencyStateVm,
            interruptStateVm,
            hardFaultStateVm,
            new DiagnosisSummaryTracker(TimeSpan.FromSeconds(5))
        );

        return new AppGraph(sessionService, mainVm, systemInfo, uiRefreshSettings);
    }
}
