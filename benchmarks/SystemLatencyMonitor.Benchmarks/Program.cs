using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using SystemLatencyMonitor.Analysis.Diagnosis;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.Domain;
using SystemLatencyMonitor.UI.ViewModels;

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);

// ────────────────────────────────────────────────────────────────────────────────────────────────
// Baseline allocation benchmarks for heapless refactoring plan
// ────────────────────────────────────────────────────────────────────────────────────────────────

[MemoryDiagnoser]
public class InterruptStateProjectorBenchmarks
{
    private SessionInterruptEvent[] _chunk = Array.Empty<SessionInterruptEvent>();

    [GlobalSetup]
    public void GlobalSetup()
    {
        var driverInfo = new SessionDriverInfo(
            "ndis.sys",
            "NDIS Network Adapter",
            "Microsoft Corporation",
            "10.0.19041.1",
            @"C:\Windows\System32\drivers\ndis.sys",
            0x1000UL,
            4096UL
        );
        _chunk = new SessionInterruptEvent[100];
        for (var i = 0; i < _chunk.Length; i++)
        {
            _chunk[i] = new SessionInterruptEvent(
                SessionInterruptKind.Dpc,
                driverInfo,
                0x1234UL,
                (byte)(i % 8),
                (i % 10) * 10D,
                100L + i
            );
        }
    }

    [Benchmark(Description = "DriverTableViewModel.AccumulateAndBuildSnapshot (via projector)")]
    public void AccumulateAndBuildSnapshot()
    {
        using var projector = new InterruptStateProjector();
        var snapshot = projector.AccumulateAndBuildSnapshot(_chunk);
        snapshot.DpcRows?.Dispose();
        snapshot.IsrRows?.Dispose();
        snapshot.AllRecentEvents.Dispose();
        snapshot.IsrRecentEvents.Dispose();
        snapshot.DpcRecentEvents.Dispose();
    }
}

[MemoryDiagnoser]
public class ProcessHardFaultProjectorBenchmarks
{
    private ProcessHardFaultProjector _projector = null!;
    private SessionProcessHardFaultSample[] _samples = Array.Empty<SessionProcessHardFaultSample>();

    [GlobalSetup]
    public void GlobalSetup()
    {
        _projector = new ProcessHardFaultProjector();
        _samples = new SessionProcessHardFaultSample[50];
        for (var i = 0; i < _samples.Length; i++)
        {
            _samples[i] = new SessionProcessHardFaultSample(
                1000 + i,
                $"Process{i}.exe",
                i % 5,
                (i % 5) * 0.5D,
                (i % 10) * 1D,
                (i % 3) * 2D,
                (i % 3) * 0.1D,
                100D + i,
                1.5D,
                4096UL * (ulong)(i + 1),
                8192UL * (ulong)(i + 1),
                16384UL * (ulong)(i + 1),
                32768UL * (ulong)(i + 1)
            );
        }
    }

    [Benchmark(Description = "ProcessViewModel.AccumulateAndBuildSnapshot (via projector)")]
    public void AccumulateAndBuildSnapshot()
    {
        var snapshot = _projector.AccumulateAndBuildSnapshot(_samples);
        snapshot.Rows?.Dispose();
    }
}

[MemoryDiagnoser]
public class CpuPanelViewModelBenchmarks
{
    private SessionInterruptEvent[] _chunk = Array.Empty<SessionInterruptEvent>();

    [GlobalSetup]
    public void GlobalSetup()
    {
        var driverInfo = new SessionDriverInfo(
            "ntoskrnl.exe",
            "NT Kernel",
            "Microsoft Corporation",
            "10.0.19041.1",
            @"C:\Windows\System32\ntoskrnl.exe",
            0x1000UL,
            8192UL
        );
        _chunk = new SessionInterruptEvent[100];
        for (var i = 0; i < _chunk.Length; i++)
        {
            _chunk[i] = new SessionInterruptEvent(
                i % 2 == 0 ? SessionInterruptKind.Dpc : SessionInterruptKind.Isr,
                driverInfo,
                0x5678UL,
                (byte)(i % Environment.ProcessorCount),
                (i % 15) * 5D,
                200L + i
            );
        }
    }

    // NOTE: Cannot benchmark CpuPanelViewModel.AccumulateAndBuildSnapshot directly since it's
    // private and tightly coupled with ViewModel state. This benchmark measures the snapshot
    // preparation overhead that would be similar.
    [Benchmark(Description = "CpuPanelViewModel snapshot preparation (simulated)")]
    public void SimulateSnapshotPreparation()
    {
        var cpuStates = new Dictionary<int, (long isrCount, long dpcCount, double totalMs)>();
        for (var i = 0; i < _chunk.Length; i++)
        {
            var sample = _chunk[i];
            if (!cpuStates.ContainsKey(sample.CpuIndex))
            {
                cpuStates[sample.CpuIndex] = (0, 0, 0D);
            }

            var state = cpuStates[sample.CpuIndex];
            if (sample.Kind == SessionInterruptKind.Isr)
            {
                cpuStates[sample.CpuIndex] = (
                    state.isrCount + 1,
                    state.dpcCount,
                    state.totalMs + sample.DurationMicroseconds / 1000D
                );
            }
            else
            {
                cpuStates[sample.CpuIndex] = (
                    state.isrCount,
                    state.dpcCount + 1,
                    state.totalMs + sample.DurationMicroseconds / 1000D
                );
            }
        }

        var rows = cpuStates.Values.ToArray();
    }
}

[MemoryDiagnoser]
public class MetricTrendViewModelBenchmarks
{
    private MetricTrendViewModel _viewModel = null!;
    private double _nextValue;

    [GlobalSetup]
    public void GlobalSetup()
    {
        _viewModel = new MetricTrendViewModel(
            "Test Metric",
            " us",
            "No data",
            "samples",
            100D,
            showDetailText: true,
            TrendBarSeverityProfile.InterruptLatencyMicroseconds
        );
        _nextValue = 0D;
    }

    [Benchmark(Description = "MetricTrendViewModel.PrepareNextSample")]
    public void PrepareNextSample()
    {
        var snapshot = _viewModel.PrepareNextSample(_nextValue, $"Sample {_nextValue:N0}");
        snapshot.BarsLease.Dispose();
        _nextValue += 10D;
        if (_nextValue > 1000D)
        {
            _nextValue = 0D;
        }
    }
}

// ────────────────────────────────────────────────────────────────────────────────────────────────
// Original benchmarks
// ────────────────────────────────────────────────────────────────────────────────────────────────

[MemoryDiagnoser]
public sealed class DiagnosisEngineBenchmarks
{
    private DiagnosisMessageFormatter _formatter = null!;
    private DiagnosisEntry _criticalEntry;

    [GlobalSetup]
    public void GlobalSetup()
    {
        var registry = new DriverRegistry();
        var driverIndex = registry.Register("ndis.sys".AsSpan());
        _formatter = new DiagnosisMessageFormatter(registry);
        _criticalEntry = new DiagnosisEntry(DiagnosisLevel.Critical, 100L, DiagnosisTriggerKind.Dpc, 700D, driverIndex);
    }

    [Benchmark]
    public string FormatCriticalDpcMessage() => _formatter.FormatMessage(_criticalEntry);
}

[MemoryDiagnoser]
public sealed class CpuCoreTrendStateBenchmarks
{
    private CpuCoreTrendState _state;
    private double _nextSample = 1D;

    [Benchmark]
    public void PrepareNextSample()
    {
        using var chart = _state.PrepareNextSample(
            cpuIndex: 0,
            windowMilliseconds: _nextSample,
            windowDurationMilliseconds: 250D
        );
        _nextSample++;
        if (_nextSample > 64D)
        {
            _nextSample = 1D;
        }
    }
}

[MemoryDiagnoser]
public sealed class ProcessRowStateBenchmarks
{
    private static readonly SessionProcessHardFaultSample Sample = new(
        42,
        "RuntimeBroker.exe",
        4,
        4D,
        8D,
        2D,
        3D,
        100D,
        1.2D,
        4096UL,
        0UL,
        0UL,
        0UL
    );

    private ProcessRowState _state = null!;

    [GlobalSetup]
    public void GlobalSetup()
    {
        _state = new ProcessRowState(42, "RuntimeBroker.exe");
        _state.ApplyWindow(Sample, "RuntimeBroker.exe");
    }

    [Benchmark]
    public void AdvanceWindowAndApply()
    {
        _state.AdvanceWindow();
        _state.ApplyWindow(Sample, "RuntimeBroker.exe");
    }
}
