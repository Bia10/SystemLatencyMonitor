using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using SystemLatencyMonitor.App.Services;
using ZLogger;

namespace SystemLatencyMonitor.App;

internal sealed partial class AppDiagnostics : IDisposable
{
    private const string ApplicationName = "SystemLatencyMonitor";

    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly IMessageDialogService _messageDialogService;

    private bool _dispatcherHandlerAttached;
    private bool _globalHandlersRegistered;

    private AppDiagnostics(ILoggerFactory loggerFactory, string logFilePath, IMessageDialogService messageDialogService)
    {
        _loggerFactory = loggerFactory;
        LogFilePath = logFilePath;
        _logger = loggerFactory.CreateLogger("SystemLatencyMonitor.App.Diagnostics");
        _messageDialogService = messageDialogService;
    }

    public string LogFilePath { get; }

    public ILoggerFactory LoggerFactory => _loggerFactory;

    public static AppDiagnostics Create()
    {
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ApplicationName,
            "logs"
        );
        Directory.CreateDirectory(logDirectory);

        var logFilePath = Path.Combine(logDirectory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}.log");
        var loggerFactory = Microsoft.Extensions.Logging.LoggerFactory.Create(logging =>
        {
            logging.ClearProviders();
            logging.SetMinimumLevel(LogLevel.Information);
            logging.AddZLoggerConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Error;
                options.UsePlainTextFormatter();
            });
            logging.AddZLoggerFile(logFilePath, options => options.UsePlainTextFormatter());
        });

        return new AppDiagnostics(loggerFactory, logFilePath, new Win32MessageDialogService());
    }

    public ILogger<T> CreateLogger<T>() => _loggerFactory.CreateLogger<T>();

    public ILogger CreateLogger(string categoryName) => _loggerFactory.CreateLogger(categoryName);

    internal bool DispatcherHandlerAttached => _dispatcherHandlerAttached;

    internal bool GlobalHandlersRegistered => _globalHandlersRegistered;

    internal static AppDiagnostics CreateForTests(ILoggerFactory loggerFactory, string logFilePath = "test.log") =>
        new(loggerFactory, logFilePath, NullMessageDialogService.Instance);

    public void RegisterGlobalExceptionHandlers()
    {
        if (_globalHandlersRegistered)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        _globalHandlersRegistered = true;
    }

    public void AttachAvaloniaExceptionHandling()
    {
        if (_dispatcherHandlerAttached)
        {
            return;
        }

        Dispatcher.UIThread.UnhandledException += OnDispatcherUnhandledException;
        _dispatcherHandlerAttached = true;
        _logger.ZLogInformation($"Attached Avalonia dispatcher exception handling.");
    }

    public void ShowFatalError(string message, Exception exception)
    {
        TryShowDialog(BuildFatalMessage(message, exception));
    }

    public void Dispose()
    {
        if (_dispatcherHandlerAttached)
        {
            Dispatcher.UIThread.UnhandledException -= OnDispatcherUnhandledException;
            _dispatcherHandlerAttached = false;
        }

        if (_globalHandlersRegistered)
        {
            AppDomain.CurrentDomain.UnhandledException -= OnAppDomainUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
            _globalHandlersRegistered = false;
        }

        _loggerFactory.Dispose();
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            TryLogCritical(exception, $"AppDomain unhandled exception. IsTerminating={e.IsTerminating}.");
            return;
        }

        TryLogCritical($"AppDomain unhandled non-Exception fault. IsTerminating={e.IsTerminating}.");
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        TryLogError(e.Exception, $"Unobserved task exception.");
        e.SetObserved();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryLogCritical(e.Exception, $"Unhandled Avalonia dispatcher exception.");
        e.Handled = true;
        TryShowDialog(BuildFatalMessage("An unrecoverable UI error occurred.", e.Exception));

        if (Application.Current?.ApplicationLifetime is IControlledApplicationLifetime lifetime)
        {
            lifetime.Shutdown(1);
            return;
        }

        Environment.ExitCode = 1;
    }

    private string BuildFatalMessage(string message, Exception exception) =>
        $"{message}\r\n\r\n{exception.GetType().Name}: {exception.Message}\r\n\r\nSee log: {LogFilePath}";

    private void TryLogCritical(Exception exception, string message)
    {
        try
        {
            _logger.ZLogCritical(exception, $"{message}");
        }
        catch { }
    }

    private void TryLogCritical(string message)
    {
        try
        {
            _logger.ZLogCritical($"{message}");
        }
        catch { }
    }

    private void TryLogError(Exception exception, string message)
    {
        try
        {
            _logger.ZLogError(exception, $"{message}");
        }
        catch { }
    }

    private void TryShowDialog(string message)
    {
        try
        {
            _messageDialogService.ShowError(message);
        }
        catch { }
    }

    private sealed class NullMessageDialogService : IMessageDialogService
    {
        public static readonly IMessageDialogService Instance = new NullMessageDialogService();

        public void ShowError(string message) { }
    }
}
