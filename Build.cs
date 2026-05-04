using System.Diagnostics;
using System.Runtime.CompilerServices;

var repoRoot = RepoRoot();
var command = (args.FirstOrDefault() ?? "help").ToLowerInvariant();
var commandArgs = args.Skip(1).ToArray();

return command switch
{
    "build" => Build(commandArgs),
    "test" => Test(commandArgs),
    "run" => RunApp(commandArgs),
    "project" => RunProject(commandArgs),
    "publish" => Publish(commandArgs),
    "publishaot" => PublishAot(commandArgs),
    "bench" => Bench(commandArgs),
    "format" => Format(commandArgs),
    "clean" => Clean(),
    "help" => Help(),
    _ => Help(),
};

int Build(string[] arguments)
{
    var configuration = ResolveConfiguration(arguments, "Debug");
    Run("dotnet", ["build", "SystemLatencyMonitor.slnx", "-c", configuration], repoRoot);
    return 0;
}

int Test(string[] arguments)
{
    Run("dotnet", ["test", "--solution", "SystemLatencyMonitor.slnx", .. arguments], repoRoot);
    return 0;
}

int RunApp(string[] arguments)
{
    var runArgs = new List<string>
    {
        Path.Combine("src", "SystemLatencyMonitor.App", "SystemLatencyMonitor.App.csproj"),
    };
    runArgs.AddRange(NormalizeRunArguments(arguments));
    return RunProject([.. runArgs]);
}

int RunProject(string[] arguments)
{
    if (arguments.Length == 0)
    {
        throw new InvalidOperationException("Specify a project path or project file name.");
    }

    var projectPath = ResolveProject(arguments[0], repoRoot);
    var runArgs = new List<string> { "run", "--project", projectPath };
    runArgs.AddRange(arguments.Skip(1));
    Run("dotnet", runArgs, repoRoot);
    return 0;
}

int Publish(string[] arguments)
{
    return PublishCore(arguments, enableNativeAot: false);
}

int PublishAot(string[] arguments)
{
    return PublishCore(arguments, enableNativeAot: true);
}

int Bench(string[] arguments)
{
    string[] benchmarkArgs = arguments.Length == 0 ? ["--filter", "*"] : arguments;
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
}

int Format(string[] arguments)
{
    var verify = arguments.Length > 0 && string.Equals(arguments[0], "check", StringComparison.OrdinalIgnoreCase);
    string[] formatterArgs = verify
        ? ["tool", "run", "csharpier", "--", "check", "."]
        : ["tool", "run", "csharpier", "--", "format", "."];

    Run("dotnet", ["tool", "restore"], repoRoot);
    Run("dotnet", formatterArgs, repoRoot);

    foreach (var project in ProjectFiles(repoRoot))
    {
        var relativeProject = Path.GetRelativePath(repoRoot, project);
        Run("dotnet", BuildFormatArgs("style", relativeProject, verify), repoRoot);
        Run("dotnet", BuildFormatArgs("analyzers", relativeProject, verify), repoRoot);
    }

    return 0;
}

int Clean()
{
    DeleteIfPresent(Path.Combine(repoRoot, "artifacts"));
    DeleteIfPresent(Path.Combine(repoRoot, "publish"));
    Run("dotnet", ["clean", "SystemLatencyMonitor.slnx"], repoRoot);
    return 0;
}

int Help()
{
    Console.WriteLine(
        @"Usage: dotnet run --file Build.cs -- <command> [args]

Commands:
    build [config]          Build the solution (default: Debug)
    test [args]             Run solution tests with forwarded dotnet test args
    run [config] [-- args]  Run the desktop app (default: Debug)
    project <csproj> [args] Run any project by path or project file name
    publish [rid] [config]  Publish the app (default: win-x64 Release)
    publishAOT [rid] [config] Publish the app with Native AOT enabled
    bench [args]            Run BenchmarkDotNet benchmarks
    format [check]          Run CSharpier plus dotnet format style/analyzers
    clean                   Delete artifacts and publish output, then clean the solution
    help                    Show this command list"
    );
    return 0;
}

static void DeleteIfPresent(string path)
{
    if (!Directory.Exists(path))
    {
        return;
    }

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
    {
        return directPath;
    }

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

static string ResolveConfiguration(string[] arguments, string defaultConfiguration)
{
    for (var index = 0; index < arguments.Length; index++)
    {
        if ((arguments[index] == "-c" || arguments[index] == "--configuration") && index + 1 < arguments.Length)
        {
            return arguments[index + 1];
        }
    }

    return arguments.FirstOrDefault(static argument => !argument.StartsWith('-')) ?? defaultConfiguration;
}

static IEnumerable<string> NormalizeRunArguments(string[] arguments)
{
    if (arguments.Length == 0)
    {
        return ["-c", "Debug"];
    }

    if (arguments[0].StartsWith('-') || arguments[0] == "--")
    {
        return arguments;
    }

    return ["-c", arguments[0], .. arguments.Skip(1)];
}

int PublishCore(string[] arguments, bool enableNativeAot)
{
    const string defaultRuntimeIdentifier = "win-x64";
    const string defaultConfiguration = "Release";

    var runtimeIdentifier = defaultRuntimeIdentifier;
    var configuration = defaultConfiguration;
    var hasRuntimeOption = false;
    var hasConfigurationOption = false;
    var hasOutputOption = false;
    var positional = new List<string>();
    var forwardedArguments = new List<string>();

    for (var index = 0; index < arguments.Length; index++)
    {
        var argument = arguments[index];

        if ((argument == "-r" || argument == "--runtime") && index + 1 < arguments.Length)
        {
            runtimeIdentifier = arguments[index + 1];
            hasRuntimeOption = true;
            forwardedArguments.Add(argument);
            forwardedArguments.Add(arguments[index + 1]);
            index++;
            continue;
        }

        if ((argument == "-c" || argument == "--configuration") && index + 1 < arguments.Length)
        {
            configuration = arguments[index + 1];
            hasConfigurationOption = true;
            forwardedArguments.Add(argument);
            forwardedArguments.Add(arguments[index + 1]);
            index++;
            continue;
        }

        if ((argument == "-o" || argument == "--output") && index + 1 < arguments.Length)
        {
            hasOutputOption = true;
            forwardedArguments.Add(argument);
            forwardedArguments.Add(arguments[index + 1]);
            index++;
            continue;
        }

        if (argument.StartsWith('-'))
        {
            forwardedArguments.Add(argument);
            continue;
        }

        positional.Add(argument);
    }

    if (positional.Count > 2)
    {
        throw new InvalidOperationException("publish accepts at most [rid] [config] as positional arguments.");
    }

    if (!hasRuntimeOption && positional.Count > 0)
    {
        runtimeIdentifier = positional[0];
    }

    if (!hasConfigurationOption && positional.Count > 1)
    {
        configuration = positional[1];
    }

    var publishArgs = new List<string>
    {
        "publish",
        Path.Combine("src", "SystemLatencyMonitor.App", "SystemLatencyMonitor.App.csproj"),
    };

    if (!hasConfigurationOption)
    {
        publishArgs.Add("-c");
        publishArgs.Add(configuration);
    }

    if (!hasRuntimeOption)
    {
        publishArgs.Add("-r");
        publishArgs.Add(runtimeIdentifier);
    }

    if (!hasOutputOption)
    {
        publishArgs.Add("-o");
        publishArgs.Add(Path.Combine("publish", runtimeIdentifier));
    }

    if (enableNativeAot)
    {
        publishArgs.Add("-p:EnableNativeAot=true");
    }

    publishArgs.AddRange(forwardedArguments);
    Run("dotnet", publishArgs, repoRoot);
    return 0;
}

static string[] BuildFormatArgs(string command, string projectPath, bool verify)
{
    var args = new List<string> { "format", command, projectPath, "--no-restore" };

    if (verify)
    {
        args.Add("--verify-no-changes");
    }

    return [.. args];
}

static void Run(string fileName, IEnumerable<string> arguments, string workingDirectory)
{
    var startInfo = new ProcessStartInfo(fileName) { WorkingDirectory = workingDirectory, UseShellExecute = false };

    foreach (var argument in arguments)
    {
        startInfo.ArgumentList.Add(argument);
    }

    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Failed to start {fileName}.");
    process.WaitForExit();

    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"{fileName} exited with code {process.ExitCode}.");
    }
}

static string RepoRoot([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
