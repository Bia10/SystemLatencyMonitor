using System.Diagnostics;
using System.Runtime.CompilerServices;

var repoRoot = RepoRoot();
var filteredArgs = args.Where(static arg => !string.Equals(arg, "--aot", StringComparison.OrdinalIgnoreCase)).ToArray();
var enableNativeAot = filteredArgs.Length != args.Length;
var runtimeIdentifier = filteredArgs.Length > 0 ? filteredArgs[0] : "win-x64";
var configuration = filteredArgs.Length > 1 ? filteredArgs[1] : "Release";
var projectPath = Path.Combine(repoRoot, "src", "SystemLatencyMonitor.App", "SystemLatencyMonitor.App.csproj");
var outputPath = Path.Combine(repoRoot, "publish", runtimeIdentifier);

Directory.CreateDirectory(outputPath);

var publishArgs = new List<string>
{
    "publish",
    projectPath,
    "-c",
    configuration,
    "-r",
    runtimeIdentifier,
    "-o",
    outputPath,
};

if (enableNativeAot)
{
    publishArgs.Add("-p:EnableNativeAot=true");
}

Run("dotnet", publishArgs, repoRoot);

Console.WriteLine($"Published {(enableNativeAot ? "Native AOT " : string.Empty)}output to {outputPath}");
return 0;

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
