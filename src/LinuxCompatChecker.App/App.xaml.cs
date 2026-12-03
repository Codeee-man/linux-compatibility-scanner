using System.Windows;
using System.Windows.Threading;
using LinuxCompatChecker.App.Services;
using LinuxCompatChecker.Presentation.Services;
using LinuxCompatChecker.Presentation.ViewModels;

namespace LinuxCompatChecker.App;

/// <summary>
/// Application entry point and composition root. Wires <see cref="SettingsService"/> and <see cref="ThemeService"/>
/// before any window is created, so every window inherits the persisted accent and font. No scan and no network
/// request happens at launch: the user starts scans explicitly.
/// </summary>
public partial class App : Application
{
    private MainViewModel? _mainViewModel;

    /// <summary>Local JSON settings (accent, font, offline mode, auto-open log).</summary>
    public SettingsService SettingsService { get; } = new();

    /// <summary>Central theme module; publishes DynamicResource brushes and fonts.</summary>
    public ThemeService ThemeService { get; private set; } = null!;

    /// <summary>Read-only scan pipeline (scanners, compatibility sources, log). Idle until a scan is requested.</summary>
    public ScanServices ScanServices { get; } = new();

    /// <summary>Typed access to the running application instance.</summary>
    public static new App Current => (App)Application.Current;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterCrashHandlers();

        SettingsService.Load();
        ThemeService = new ThemeService(Resources, SettingsService);

        _mainViewModel = new MainViewModel(
            ScanServices,
            SettingsService,
            new WpfDialogService(SettingsService),
            new UnknownAppExportService(),
            new ShellUrlLauncher(),
            new WpfDispatcher(Dispatcher));

        var window = new MainWindow { DataContext = _mainViewModel };
        MainWindow = window;
        window.Show();
    }

    /// <summary>
    /// Global exception handlers: write a sanitized crash summary to <c>%LOCALAPPDATA%\LinuxCompatChecker\crash.log</c>
    /// and show a clean error status instead of terminating silently. Nothing is sent anywhere.
    /// </summary>
    private void RegisterCrashHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        CrashLogWriter.TryWrite(e.Exception, "Dispatcher");
        _mainViewModel?.ReportUnexpectedError(e.Exception);
        e.Handled = true; // keep the window alive; the user sees the error state
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            CrashLogWriter.TryWrite(exception, e.IsTerminating ? "AppDomain (terminating)" : "AppDomain");
            _mainViewModel?.ReportUnexpectedError(exception);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        CrashLogWriter.TryWrite(e.Exception, "TaskScheduler");
        _mainViewModel?.ReportUnexpectedError(e.Exception);
        e.SetObserved();
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        _mainViewModel?.Dispose();
        ThemeService?.Dispose();
        ScanServices.Dispose();
        base.OnExit(e);
    }
}
