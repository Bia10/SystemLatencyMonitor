# SystemLatencyMonitor Scaffold Plan

- [x] Inventory existing solution and identify missing repository-baseline files from the scaffold guide.
- [x] Add root repository files and documentation adapted to the current app structure.
- [x] Add GitHub workflow, issue templates, and PR template.
- [x] Initialize local git, create the private GitHub repository under Bia10, and configure origin.
- [x] Run formatting and validation commands, then capture outcomes.
- [x] Commit and push the scaffold without co-authors.

## Results

- Added the repository baseline, CI metadata, formatting/tooling config, and file-based automation around the existing app solution.
- Fixed `test.cs` to use `dotnet test --solution` for the installed .NET 10 SDK.
- Changed default publish to standard self-contained output and made Native AOT an explicit `--aot` opt-in because the current Avalonia DataGrid dependency is not AOT-clean.
- Validated with Release build, Release tests with coverage, CSharpier check, and Windows `win-x64` publish.
