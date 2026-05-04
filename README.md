# SystemLatencyMonitor

![.NET](https://img.shields.io/badge/.NET-10-5C2D91?logo=.NET&labelColor=gray)
![C#](https://img.shields.io/badge/C%23-14-239120?labelColor=gray)
[![Build Status](https://github.com/Bia10/SystemLatencyMonitor/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Bia10/SystemLatencyMonitor/actions/workflows/ci.yml)
[![License](https://img.shields.io/github/license/Bia10/SystemLatencyMonitor)](https://github.com/Bia10/SystemLatencyMonitor/blob/main/LICENSE)

SystemLatencyMonitor is a Windows desktop ETW monitor for DPC, ISR, CPU interrupt, driver, and hard-fault latency analysis. It captures kernel telemetry, aggregates it in-process, and presents live diagnostics through an Avalonia UI.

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

## Getting Started

### Prerequisites

- Windows 10 or 11 x64
- .NET SDK 10.0.203 or newer 10.0 patch SDK
- Administrator privileges when running the desktop app
- Visual Studio Build Tools with the C++ toolchain when using NativeAOT publish

### Setup

```shell
dotnet tool restore
```

### Build

```shell
dotnet run --file Build.cs -- build Release
```

### Run

```shell
dotnet run --file Build.cs -- project SystemLatencyMonitor.App.csproj -c Release
```

### Test

```shell
dotnet run --file Build.cs -- test -c Release
```

### Publish

```shell
dotnet run --file Build.cs -- publish win-x64 Release
```

Optional Native AOT publish:

```shell
dotnet run --file Build.cs -- publishAOT win-x64 Release
```

## Releases

GitHub releases are published through the manual Release workflow.

1. Open Actions and select Release.
2. Choose Run workflow.
3. Enter a version without the `v` prefix, for example `1.0.0`.
4. The workflow creates `v1.0.0`, publishes the `win-x64` build, and uploads the zip to the GitHub release.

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
dotnet run --file Build.cs -- help
```

Formatting checks:

```shell
dotnet run --file Build.cs -- format
dotnet run --file Build.cs -- format check
```

## License

[MIT](https://github.com/Bia10/SystemLatencyMonitor/blob/main/LICENSE) Copyright (c) 2026 Bia10
