# Contributing to SystemLatencyMonitor

Thank you for contributing.

## How to Contribute

1. Create a scoped branch from `main`, for example `feature/<scope>-<summary>` or `fix/<scope>-<summary>`.
2. Run `dotnet tool restore` after cloning to install local tools.
3. Run `dotnet run --file Build.cs -- format` before committing.
4. Verify the repository passes:

```shell
dotnet build SystemLatencyMonitor.slnx -c Release
dotnet run --file Build.cs -- test -c Release
dotnet run --file Build.cs -- format check
```

5. Push the branch and open a draft pull request against `main`.

## Reporting Issues

Use GitHub Issues for bugs and feature requests.
