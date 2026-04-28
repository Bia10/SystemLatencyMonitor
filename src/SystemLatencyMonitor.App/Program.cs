using System.Runtime;
using Avalonia;
using SystemLatencyMonitor.App;
using ZLogger;

AppDiagnostics? diagnostics = null;
Microsoft.Extensions.Logging.ILogger? bootstrapLogger = null;
AppGraph? graph = null;
var exitCode = 1;

try
{
    diagnostics = AppDiagnostics.Create();
    diagnostics.RegisterGlobalExceptionHandlers();

    bootstrapLogger = diagnostics.CreateLogger("SystemLatencyMonitor.App.Bootstrap");
    bootstrapLogger.ZLogInformation($"Diagnostics initialized. Log file: {diagnostics.LogFilePath}");

    if (!IsElevated())
    {
        bootstrapLogger.ZLogInformation($"Process is not elevated. Relaunching with administrator privileges.");
        RelaunchElevated();
        exitCode = 0;
    }
    else
    {
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        bootstrapLogger.ZLogInformation($"Configured GC latency mode: {GCSettings.LatencyMode}.");

        bootstrapLogger.ZLogInformation($"Building application graph.");
        graph = AppCompositionRoot.Build(diagnostics.LoggerFactory);
        bootstrapLogger.ZLogInformation(
            $"Starting Avalonia desktop lifetime. Latency session startup is deferred until the UI thread is initialized."
        );

        exitCode = BuildAvaloniaApp(graph, diagnostics).StartWithClassicDesktopLifetime(args);
    }
}
catch (Exception ex)
{
    bootstrapLogger?.ZLogCritical(ex, $"Fatal startup failure.");
    diagnostics?.ShowFatalError("SystemLatencyMonitor failed to start.", ex);
    exitCode = 1;
}
finally
{
    if (graph is not null)
    {
        var disposeTask = AsyncDisposeTimeout.DisposeAsync(
            graph,
            TimeSpan.FromSeconds(5),
            bootstrapLogger,
            "application graph"
        );
        await disposeTask.ConfigureAwait(false);
    }

    if (diagnostics is not null)
    {
        await DisposeDiagnosticsAsync(diagnostics, TimeSpan.FromSeconds(1)).ConfigureAwait(false);
    }
}

Environment.Exit(exitCode);
return exitCode;

static async Task DisposeDiagnosticsAsync(AppDiagnostics diagnostics, TimeSpan timeout)
{
    try
    {
        await Task.Run(diagnostics.Dispose).WaitAsync(timeout).ConfigureAwait(false);
    }
    catch (TimeoutException)
    {
        // Logger shutdown is best-effort only. Process exit must not wait on background log flush.
    }
    catch
    {
        // Final process termination should continue even if diagnostic cleanup faults.
    }
}

static AppBuilder BuildAvaloniaApp(AppGraph graph, AppDiagnostics diagnostics) =>
    AppBuilder.Configure(() => new App(graph, diagnostics)).UsePlatformDetect().UseSkia();

static bool IsElevated()
{
    using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
    return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(
        System.Security.Principal.WindowsBuiltInRole.Administrator
    );
}

static void RelaunchElevated()
{
    var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Process path is not available.");
    using var elevatedProcess = System.Diagnostics.Process.Start(
        new System.Diagnostics.ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas" }
    );
}
