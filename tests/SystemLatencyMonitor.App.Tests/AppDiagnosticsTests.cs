using Microsoft.Extensions.Logging.Abstractions;
using SystemLatencyMonitor.App;

namespace SystemLatencyMonitor.App.Tests;

public sealed class AppDiagnosticsTests
{
    [Test]
    public async Task RegisterGlobalExceptionHandlers_IsIdempotentAndDisposedCleanly()
    {
        using var diagnostics = AppDiagnostics.CreateForTests(NullLoggerFactory.Instance);

        diagnostics.RegisterGlobalExceptionHandlers();
        diagnostics.RegisterGlobalExceptionHandlers();

        await Assert.That(diagnostics.GlobalHandlersRegistered).IsTrue();

        diagnostics.Dispose();

        await Assert.That(diagnostics.GlobalHandlersRegistered).IsFalse();
    }

    [Test]
    public async Task AttachAvaloniaExceptionHandling_IsIdempotentAndDisposedCleanly()
    {
        using var diagnostics = AppDiagnostics.CreateForTests(NullLoggerFactory.Instance);

        diagnostics.AttachAvaloniaExceptionHandling();
        diagnostics.AttachAvaloniaExceptionHandling();

        await Assert.That(diagnostics.DispatcherHandlerAttached).IsTrue();

        diagnostics.Dispose();

        await Assert.That(diagnostics.DispatcherHandlerAttached).IsFalse();
    }
}
