using System.Diagnostics;
using System.Runtime.CompilerServices;

var repoRoot = RepoRoot();
var command = args.FirstOrDefault() ?? "help";
var commandArgs = args.Skip(1).ToArray();

return command switch
{
    "build" => Build(commandArgs),
    "test" => Test(commandArgs),
    "run" => RunApp(commandArgs),
    "publish" => Publish(commandArgs),
    "bench" => Bench(commandArgs),
    "format" => Format(commandArgs),
    "clean" => Clean(),
    "help" => Help(),
    _ => Help(),
};

int Build(string[] arguments)
{
    var configuration = arguments.FirstOrDefault() ?? "Debug";
    Run("dotnet", ["build", "SystemLatencyMonitor.slnx", "-c", configuration], repoRoot);
    return 0;
}

int Test(string[] arguments)
{
    Run("dotnet", ["run", "--file", "test.cs", "--", .. arguments], repoRoot);
    return 0;
}

int RunApp(string[] arguments)
{
    var configuration = arguments.FirstOrDefault() ?? "Debug";
    var appArgs = arguments.Skip(1).ToArray();
    var runArgs = new List<string>
    {
        "run",
        "--project",
        Path.Combine("src", "SystemLatencyMonitor.App", "SystemLatencyMonitor.App.csproj"),
        "-c",
        configuration,
    };

    if (appArgs.Length > 0)
    {
        runArgs.Add("--");
        runArgs.AddRange(appArgs);
    }

    Run("dotnet", runArgs, repoRoot);
    return 0;
}

int Publish(string[] arguments)
{
    Run("dotnet", ["run", "--file", "publish-aot.cs", "--", .. arguments], repoRoot);
    return 0;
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
        """
        Usage: dotnet run --file Build.cs -- <command> [args]

        Commands:
          build [config]          Build the solution (default: Debug)
          test [args]             Run the test helper script with forwarded args
          run [config] [-- args]  Run the desktop app (default: Debug)
          publish [args]          Publish the app (pass --aot to opt into Native AOT)
          bench [args]            Run BenchmarkDotNet benchmarks
          format [check]          Run CSharpier plus dotnet format style/analyzers
          clean                   Delete artifacts and publish output, then clean the solution
          help                    Show this command list
        """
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
