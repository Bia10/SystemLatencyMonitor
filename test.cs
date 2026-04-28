using System.Diagnostics;
using System.Runtime.CompilerServices;

var repoRoot = RepoRoot();
var command = new List<string> { "test", "--solution", "SystemLatencyMonitor.slnx" };

if (args.Length == 0)
{
    command.AddRange(["-c", "Release"]);
}
else
{
    command.AddRange(args);
}

if (!command.Contains("--coverage", StringComparer.OrdinalIgnoreCase))
{
    command.Add("--coverage");
}

if (!command.Contains("--coverage-output-format", StringComparer.OrdinalIgnoreCase))
{
    command.AddRange(["--coverage-output-format", "cobertura"]);
}

Run("dotnet", command, repoRoot);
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
