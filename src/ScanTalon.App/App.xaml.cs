using System.Windows;
using System.Windows.Threading;
using ScanTalon.App.Localization;
using ScanTalon.App.Services;
using ScanTalon.App.ViewModels;
using ScanTalon.App.Views;
using ScanTalon.Application;
using ScanTalon.Application.Documents;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Infrastructure;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App;

/// <summary>
/// The application: composes the services (dependency injection), sets the language, shows the
/// main window, and catches errors nothing else handled.
/// </summary>
/// <remarks>
/// The .NET generic host is used for its dependency injection and logging, as in a server app; the
/// layers register themselves (<c>AddScannerApplication</c>, <c>AddScannerInfrastructure</c>) and the
/// app adds its own view models and UI services. Everything is a singleton: there is one window and
/// one document per process.
/// </remarks>
public partial class App : System.Windows.Application
{
    private readonly IHost _host;

    /// <summary>Builds the service container; nothing is shown yet.</summary>
    public App()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Logging.AddProvider(new FileLoggerProvider(SettingsStore.AppDataFolder));

        builder.Services
            .AddScannerApplication()
            .AddScannerInfrastructure();

        // One forwarder instance handles all three notifications, so register it once and map each interface to it.
        builder.Services.AddSingleton<NotificationForwarder>();
        builder.Services.AddSingleton<INotificationHandler<DocumentChangedNotification>>(sp => sp.GetRequiredService<NotificationForwarder>());
        builder.Services.AddSingleton<INotificationHandler<ScanProgressNotification>>(sp => sp.GetRequiredService<NotificationForwarder>());
        builder.Services.AddSingleton<INotificationHandler<ExportProgressNotification>>(sp => sp.GetRequiredService<NotificationForwarder>());

        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddSingleton<ThemeService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<IMailService, MailService>();
        builder.Services.AddSingleton<IPrintService, PrintService>();
        builder.Services.AddSingleton<Toasts>();
        builder.Services.AddSingleton<AppearanceViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        _host = builder.Build();
    }

    /// <summary>Applies the remembered language and shows the main window.</summary>
    protected override async void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;

        // Before any window exists, so the first texts are already in the right language.
        Localizer.Instance.SetLanguage(_host.Services.GetRequiredService<SettingsStore>().Settings.Language);

        await _host.StartAsync();

        var window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
        base.OnStartup(e);
    }

    /// <summary>Stops the host (and with it the services) when the app closes.</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        // Synchronously: after an await in an async void OnExit the process may already be gone, and
        // the services (the page store removing its folder) would never be disposed.
        _host.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        _host.Dispose();
        base.OnExit(e);
    }

    /// <summary>Last line of defence: log the error, tell the user, and keep the app running.</summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _host.Services.GetRequiredService<ILogger<App>>().LogCritical(e.Exception, "Unhandled error");
        _host.Services.GetRequiredService<MainViewModel>().ShowError(e.Exception);
        e.Handled = true;
    }
}
