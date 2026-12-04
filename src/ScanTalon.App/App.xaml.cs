using System.Windows;
using System.Windows.Threading;
using ScanTalon.App.Services;
using ScanTalon.App.ViewModels;
using ScanTalon.App.Views;
using ScanTalon.Application;
using ScanTalon.Application.Documents;
using ScanTalon.Infrastructure;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App;

public partial class App : System.Windows.Application
{
    private readonly IHost _host;

    public App()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Logging.AddProvider(new FileLoggerProvider(SettingsStore.AppDataFolder));

        builder.Services
            .AddScannerApplication()
            .AddScannerInfrastructure();

        builder.Services.AddSingleton<NotificationForwarder>();
        builder.Services.AddSingleton<INotificationHandler<DocumentChangedNotification>>(sp => sp.GetRequiredService<NotificationForwarder>());
        builder.Services.AddSingleton<INotificationHandler<ScanProgressNotification>>(sp => sp.GetRequiredService<NotificationForwarder>());
        builder.Services.AddSingleton<INotificationHandler<ScanTalon.Application.Documents.Commands.ExportProgressNotification>>(sp => sp.GetRequiredService<NotificationForwarder>());
        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        _host = builder.Build();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        await _host.StartAsync();

        var window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
        base.OnStartup(e);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        await _host.StopAsync(TimeSpan.FromSeconds(2));
        _host.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _host.Services.GetRequiredService<ILogger<App>>().LogCritical(e.Exception, "Uhåndtert feil");
        _host.Services.GetRequiredService<MainViewModel>().ShowError(e.Exception);
        e.Handled = true;
    }
}
