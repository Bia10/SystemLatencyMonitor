# SystemLatencyMonitor

![.NET](https://img.shields.io/badge/.NET-10-5C2D91?logo=.NET&labelColor=gray)
![C#](https://img.shields.io/badge/C%23-14-239120?labelColor=gray)
[![Build Status](https://github.com/Bia10/SystemLatencyMonitor/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Bia10/SystemLatencyMonitor/actions/workflows/ci.yml)
[![License](https://img.shields.io/github/license/Bia10/SystemLatencyMonitor)](https://github.com/Bia10/SystemLatencyMonitor/blob/main/LICENSE)

SystemLatencyMonitor is a Windows desktop ETW monitor for investigating interrupt and memory-pressure problems that show up as audio dropouts, frame pacing issues, stutter, or short system stalls. It captures kernel ETW telemetry, resolves driver metadata, aggregates event streams in-process, and presents the results through a live Avalonia dashboard.

The app focuses on the parts of Windows latency that are usually buried in tracing tools: ISR and DPC execution time, per-driver interrupt cost, CPU-level activity, reported hard faults, soft-fault counts, and a rolling diagnosis summary built from the current session.

## Architecture

```text
src/
|- SystemLatencyMonitor.Contracts  Shared session and event contracts
|- SystemLatencyMonitor.Domain     Domain models, registries, and thresholds
|- SystemLatencyMonitor.Kernel     ETW capture, symbol resolution, and sampling
|- SystemLatencyMonitor.Analysis   Aggregation and diagnosis pipelines
|- SystemLatencyMonitor.UI         Avalonia view models and views
`- SystemLatencyMonitor.App        Desktop entry point and composition root
```

## What It Shows

- ISR-derived latency trend with current, rolling-window peak, and session peak values.
- Per-driver DPC and ISR tables with totals, peaks, event counts, bucketed duration ranges, image range, image size, company, version, and full path metadata.
- Per-core live interrupt charts so spikes can be correlated to individual CPUs instead of only session-wide summaries.
- Process hard-fault and soft-fault views, including rates, stall impact, memory counters, and the most recent backing file for sampled hard faults.
- Rolling diagnosis output that raises warnings and critical states for elevated latency and long DPC durations.
- Configurable UI refresh cadence so the dashboard can trade lower display latency for lower UI overhead.

## Timing And Accuracy

SystemLatencyMonitor reads raw kernel ETW events and keeps their timestamps in the same high-resolution timing domain reported by the trace session. That makes the underlying event durations suitable for microsecond-scale analysis, but the on-screen dashboard is intentionally not a zero-latency view of those events.

Current values reach the UI after capture, aggregation, dispatch onto the UI thread, and the next render update. Per-event streams are coalesced to the selected UI refresh rate, so the visible dashboard inherently trails the newest raw event by roughly one UI frame plus normal processing overhead. Aggregated driver and fault summaries are also windowed on a 250 ms live aggregation interval, and process snapshots are sampled on a 250 ms interval, so those panels are designed for trend analysis rather than exact event-by-event replay.

The latency chart is also an ISR-derived latency proxy, not a full end-to-end measurement of device-to-application latency. It is best used to spot interrupt-service spikes and sustained degradation, then correlate those spikes with the driver, CPU, and fault panels rather than treat the UI as a hard real-time instrument.

## Getting Started

### Prerequisites

- Windows 10 or 11 x64
- .NET SDK 10.0.203 or newer 10.0 patch SDK
- Administrator privileges when running the desktop app
- Visual Studio Build Tools with the C++ toolchain when using NativeAOT publish

### Setup

```shell
dotnet tool restore
pre-commit install   # optional
```

### Build

```shell
dotnet run Build.cs build Release
```

### Run

```shell
dotnet run Build.cs run Release
```

### Test

```shell
dotnet run Build.cs -- test -c Release
```

### Publish

```shell
dotnet run Build.cs publish
```

Optional Native AOT publish:

```shell
dotnet run Build.cs publishaot
```

Extra `dotnet publish` switches can still be forwarded after the optional RID and configuration, for example:

```shell
dotnet run Build.cs -- publish win-x64 Release --no-restore --output .\publish_output
```

## Solution Structure

| Area | Responsibility |
| --- | --- |
| `src/SystemLatencyMonitor.Contracts` | Contracts shared across capture, analysis, and UI layers |
| `src/SystemLatencyMonitor.Domain` | Domain models, registries, and business rules |
| `src/SystemLatencyMonitor.Kernel` | Windows ETW collection, page-fault decoding, symbol lookup |
| `src/SystemLatencyMonitor.Analysis` | Aggregators and diagnosis engine |
| `src/SystemLatencyMonitor.UI` | Avalonia view models and views |
| `src/SystemLatencyMonitor.App` | Desktop bootstrap, diagnostics, and DI composition root |
| `tests/*` | TUnit coverage for analysis, app, domain, and kernel layers |
| `benchmarks/*` | BenchmarkDotNet allocation and throughput benchmarks |

## Development

Common automation is available through file-based apps at the repository root.

```shell
dotnet run Build.cs help
```

Use the outer `--` only when a later argument should be forwarded instead of being parsed by `dotnet run` itself.

Common commands:

```shell
dotnet run Build.cs build Release
dotnet run Build.cs run Release
dotnet run Build.cs -- test -c Release
dotnet run Build.cs -- bench --filter '*'
dotnet run Build.cs publish
```

Formatting checks:

```shell
dotnet run Build.cs format
dotnet run Build.cs format check
```

Recommended validation before opening a pull request:

```shell
dotnet build SystemLatencyMonitor.slnx -c Release
dotnet run Build.cs -- test -c Release
dotnet run Build.cs format check
```

## Release Process

Continuous integration runs from [CI](https://github.com/Bia10/SystemLatencyMonitor/actions/workflows/ci.yml) on pushes, pull requests, and manual dispatch. Tagged or manually triggered releases run through [Release](https://github.com/Bia10/SystemLatencyMonitor/actions/workflows/release.yml), which validates the repository, publishes the `win-x64` desktop build, and attaches release archives on GitHub Releases.

For a manual release, run the `Release` workflow with a semantic version such as `1.0.0`. The workflow creates the matching `v1.0.0` tag, uploads the source archive, and uploads the published `win-x64` package.

## License

[MIT](https://github.com/Bia10/SystemLatencyMonitor/blob/main/LICENSE) Copyright (c) 2026 Bia10
