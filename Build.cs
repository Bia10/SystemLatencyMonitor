using System.Diagnostics;
using System.Runtime.CompilerServices;

var repoRoot = RepoRoot();
var command = args.FirstOrDefault()?.ToLowerInvariant() ?? "help";
var commandArgs = args.Skip(1).ToArray();

switch (command)
{
    case "build":
        var config = commandArgs.FirstOrDefault(a => !a.StartsWith('-')) ?? "Debug";
        Run("dotnet", ["build", "SystemLatencyMonitor.slnx", "-c", config], repoRoot);
        return 0;

    case "test":
        Run("dotnet", ["test", "--solution", "SystemLatencyMonitor.slnx", .. commandArgs], repoRoot);
        return 0;

    case "run":
        var appProject = Path.Combine("src", "SystemLatencyMonitor.App", "SystemLatencyMonitor.App.csproj");
        var appConfig = commandArgs.Length > 0 && !commandArgs[0].StartsWith('-') ? commandArgs[0] : "Debug";
        var appArgs =
            commandArgs.Length > 0 && !commandArgs[0].StartsWith('-') ? commandArgs.Skip(1).ToArray() : commandArgs;
        Run("dotnet", ["run", "--project", appProject, "-c", appConfig, .. appArgs], repoRoot);
        return 0;

    case "project":
        if (commandArgs.Length == 0)
            throw new InvalidOperationException("Specify a project path or project file name.");
        var projectPath = ResolveProject(commandArgs[0], repoRoot);
        Run("dotnet", ["run", "--project", projectPath, .. commandArgs.Skip(1)], repoRoot);
        return 0;

    case "publish":
        Publish(commandArgs, enableNativeAot: false);
        return 0;

    case "publishaot":
        Publish(commandArgs, enableNativeAot: true);
        return 0;

    case "bench":
        string[] benchmarkArgs = commandArgs.Length == 0 ? ["--filter", "*"] : commandArgs;
        Run(
            "dotnet",
            [
                "run",
                "--project",
                Path.Combine("benchmarks", "SystemLatencyMonitor.Benchmarks", "SystemLatencyMonitor.Benchmarks.csproj"),
                "-c",
                "Release",
                "--",
                .. benchmarkArgs,
            ],
            repoRoot
        );
        return 0;

    case "format":
        Format(commandArgs);
        return 0;

    case "clean":
        DeleteIfPresent(Path.Combine(repoRoot, "artifacts"));
        DeleteIfPresent(Path.Combine(repoRoot, "publish"));
        Run("dotnet", ["clean", "SystemLatencyMonitor.slnx"], repoRoot);
        return 0;

    default:
        Help();
        return 0;
}

void Publish(string[] arguments, bool enableNativeAot)
{
    var nextArgumentIndex = 0;
    var rid =
        arguments.ElementAtOrDefault(nextArgumentIndex) is { } ridArg && !ridArg.StartsWith('-')
            ? arguments[nextArgumentIndex++]
            : "win-x64";
    var publishConfig =
        arguments.ElementAtOrDefault(nextArgumentIndex) is { } configArg && !configArg.StartsWith('-')
            ? arguments[nextArgumentIndex++]
            : "Release";
    var extraPublishArgs = arguments.Skip(nextArgumentIndex).ToArray();
    var hasExplicitOutput = extraPublishArgs.Any(static arg =>
        string.Equals(arg, "-o", StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "--output", StringComparison.OrdinalIgnoreCase)
    );
    List<string> publishArgs =
    [
        "publish",
        Path.Combine("src", "SystemLatencyMonitor.App", "SystemLatencyMonitor.App.csproj"),
        "-c",
        publishConfig,
        "-r",
        rid,
    ];
    if (!hasExplicitOutput)
    {
        publishArgs.Add("-o");
        publishArgs.Add(Path.Combine("publish", rid));
    }
    if (enableNativeAot)
        publishArgs.Add("-p:EnableNativeAot=true");
    publishArgs.AddRange(extraPublishArgs);
    Run("dotnet", publishArgs, repoRoot);
}

void Format(string[] arguments)
{
    var verify = arguments.Length > 0 && string.Equals(arguments[0], "check", StringComparison.OrdinalIgnoreCase);
    Run("dotnet", ["tool", "restore"], repoRoot);
    Run(
        "dotnet",
        verify ? ["tool", "run", "csharpier", "--", "check", "."] : ["tool", "run", "csharpier", "--", "format", "."],
        repoRoot
    );
    foreach (var project in ProjectFiles(repoRoot))
    {
        var rel = Path.GetRelativePath(repoRoot, project);
        string[] extra = verify ? ["--no-restore", "--verify-no-changes"] : ["--no-restore"];
        Run("dotnet", ["format", "style", rel, .. extra], repoRoot);
        Run("dotnet", ["format", "analyzers", rel, .. extra], repoRoot);
    }
}

void Help()
{
    Console.WriteLine(
        @"Usage: dotnet run Build.cs <command> [args]
       dotnet run Build.cs -- <command> [args]   (use -- when forwarding option-style args)

Commands:
    build [config]            Build the solution (default: Debug)
    test [args]               Run solution tests with forwarded dotnet test args
    run [config] [-- args]    Run the desktop app (default: Debug)
    project <csproj> [args]   Run any project by path or project file name
    publish [rid] [config] [args]    Publish the app with forwarded dotnet publish args
    publishaot [rid] [config] [args] Publish the app with Native AOT enabled
    bench [args]              Run BenchmarkDotNet benchmarks
    format [check]            Run CSharpier plus dotnet format style/analyzers
    clean                     Delete artifacts and publish output, then clean the solution
    help                      Show this command list"
    );
}

static void DeleteIfPresent(string path)
{
    if (!Directory.Exists(path))
        return;
    Directory.Delete(path, recursive: true);
    Console.WriteLine($"Deleted {path}");
}

static IEnumerable<string> ProjectFiles(string repoRoot) =>
    Directory
        .EnumerateFiles(repoRoot, "*.csproj", SearchOption.AllDirectories)
        .Where(static path => !path.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase))
        .Where(static path => !path.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase));

static string ResolveProject(string projectArgument, string repoRoot)
{
    var directPath = Path.IsPathRooted(projectArgument)
        ? projectArgument
        : Path.GetFullPath(Path.Combine(repoRoot, projectArgument));

    if (File.Exists(directPath))
        return directPath;

    var matches = ProjectFiles(repoRoot)
        .Where(path => string.Equals(Path.GetFileName(path), projectArgument, StringComparison.OrdinalIgnoreCase))
        .Concat(
            ProjectFiles(repoRoot)
                .Where(path =>
                    string.Equals(
                        Path.GetFileNameWithoutExtension(path),
                        projectArgument,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
        )
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    return matches.Length switch
    {
        1 => matches[0],
        0 => throw new FileNotFoundException($"Could not find project '{projectArgument}'."),
        _ => throw new InvalidOperationException(
            $"Project '{projectArgument}' is ambiguous: {string.Join(", ", matches.Select(Path.GetFileName))}"
        ),
    };
}

static void Run(string fileName, IEnumerable<string> arguments, string workingDirectory)
{
    var argumentList = arguments.ToArray();
    Console.WriteLine($"> {fileName} {string.Join(' ', argumentList)}");
    var startInfo = new ProcessStartInfo(fileName) { WorkingDirectory = workingDirectory, UseShellExecute = false };
    foreach (var argument in argumentList)
        startInfo.ArgumentList.Add(argument);
    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Failed to start {fileName}.");
    process.WaitForExit();
    if (process.ExitCode != 0)
        throw new InvalidOperationException($"{fileName} exited with code {process.ExitCode}.");
}

static string RepoRoot([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
