using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SystemLatencyMonitor.UI.Views;

namespace SystemLatencyMonitor.App;

public partial class App : Application
{
    private readonly AppGraph? _graph;
    private readonly AppDiagnostics? _diagnostics;
    private AppLifetimeCoordinator? _lifecycleCoordinator;

    public App() { }

    internal App(AppGraph graph, AppDiagnostics diagnostics)
    {
        _graph = graph;
        _diagnostics = diagnostics;
        _lifecycleCoordinator = CreateLifecycleCoordinator(graph, diagnostics);
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var graph = _graph ?? throw new InvalidOperationException("App was created without an AppGraph.");
        var diagnostics = _diagnostics ?? throw new InvalidOperationException("App was created without diagnostics.");
        var lifecycleCoordinator = _lifecycleCoordinator ??= CreateLifecycleCoordinator(graph, diagnostics);

        diagnostics.AttachAvaloniaExceptionHandling();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow { DataContext = graph.MainVm };
            mainWindow.Closing += OnMainWindowClosing;
            mainWindow.Closed += OnMainWindowClosed;
            desktop.MainWindow = mainWindow;
            desktop.Exit += OnDesktopExit;
            StartSessionAsync(desktop, lifecycleCoordinator);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async void StartSessionAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        AppLifetimeCoordinator lifecycleCoordinator
    )
    {
        await lifecycleCoordinator.StartSessionAsync(exitCode => desktop.Shutdown(exitCode)).ConfigureAwait(false);
    }

    private async void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        var lifecycleCoordinator = _lifecycleCoordinator;
        if (lifecycleCoordinator is null)
        {
            return;
        }

        await lifecycleCoordinator.HandleDesktopExitAsync().ConfigureAwait(false);
    }

    private void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_lifecycleCoordinator is null || sender is not Window window)
        {
            return;
        }

        var decision = _lifecycleCoordinator.BeginMainWindowClosing();
        e.Cancel = decision.Cancel;
        if (decision.DetachClosingHandler)
        {
            window.Closing -= OnMainWindowClosing;
            return;
        }

        if (!decision.BeginShutdown)
        {
            return;
        }

        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        _ = CompleteMainWindowCloseAsync(desktop);
    }

    private async Task CompleteMainWindowCloseAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var lifecycleCoordinator = _lifecycleCoordinator;
        if (lifecycleCoordinator is null)
        {
            return;
        }

        await lifecycleCoordinator.CompleteMainWindowClosingAsync().ConfigureAwait(false);
        Dispatcher.UIThread.Post(() => desktop.Shutdown());
    }

    private static AppLifetimeCoordinator CreateLifecycleCoordinator(AppGraph graph, AppDiagnostics diagnostics) =>
        new(
            graph.SessionService,
            diagnostics.CreateLogger("SystemLatencyMonitor.App.Startup"),
            diagnostics.ShowFatalError,
            static action => Dispatcher.UIThread.Post(action)
        );

    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not Window window)
        {
            return;
        }

        window.Closing -= OnMainWindowClosing;
        window.Closed -= OnMainWindowClosed;

        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        if (ReferenceEquals(desktop.MainWindow, window))
        {
            desktop.MainWindow = null;
        }

        desktop.Shutdown();
    }
}
