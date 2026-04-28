using System.Runtime.CompilerServices;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("Visual Studio Build Tools installation is only available on Windows.");
    return 1;
}

var installPath =
    args.FirstOrDefault(static arg => !string.Equals(arg, "--execute", StringComparison.OrdinalIgnoreCase))
    ?? @"C:\BuildTools";
var shouldExecute = args.Any(static arg => string.Equals(arg, "--execute", StringComparison.OrdinalIgnoreCase));
var vcvarsPath = Path.Combine(installPath, "VC", "Auxiliary", "Build", "vcvars64.bat");

if (File.Exists(vcvarsPath))
{
    Console.WriteLine($"Build Tools already installed at {installPath}");
    return 0;
}

var command =
    $"winget install --id Microsoft.VisualStudio.2022.BuildTools --exact --override \"--quiet --wait --norestart --installPath {installPath} --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended\"";

if (!shouldExecute)
{
    Console.WriteLine("Visual Studio Build Tools were not detected.");
    Console.WriteLine("Run the following command to install them:");
    Console.WriteLine(command);
    Console.WriteLine();
    Console.WriteLine("Re-run this helper with --execute to launch the install automatically.");
    return 0;
}

Console.WriteLine("Starting Visual Studio Build Tools installation...");
var process = System.Diagnostics.Process.Start(
    new System.Diagnostics.ProcessStartInfo("winget", command[7..]) { UseShellExecute = false }
);

process?.WaitForExit();
return process?.ExitCode ?? 1;

static string RepoRoot([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
