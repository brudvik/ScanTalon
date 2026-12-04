using CommunityToolkit.Mvvm.Messaging;
using ScanTalon.Application.Documents;
using ScanTalon.Application.Documents.Commands;
using MediatR;

namespace ScanTalon.App.Services;

public sealed record DocumentChangedMessage;

public sealed record ScanProgressMessage(int PagesScanned);

public sealed record ExportProgressMessage(int Page, int PageCount);

/// <summary>Bridges MediatR notifications to the UI's messenger on the UI thread, so view models do not depend on MediatR handlers.</summary>
internal sealed class NotificationForwarder :
    INotificationHandler<DocumentChangedNotification>,
    INotificationHandler<ScanProgressNotification>,
    INotificationHandler<ExportProgressNotification>
{
    public Task Handle(DocumentChangedNotification notification, CancellationToken cancellationToken) =>
        Send(new DocumentChangedMessage());

    public Task Handle(ScanProgressNotification notification, CancellationToken cancellationToken) =>
        Send(new ScanProgressMessage(notification.PagesScanned));

    public Task Handle(ExportProgressNotification notification, CancellationToken cancellationToken) =>
        Send(new ExportProgressMessage(notification.Page, notification.PageCount));

    private static Task Send<TMessage>(TMessage message) where TMessage : class
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => WeakReferenceMessenger.Default.Send(message));
        return Task.CompletedTask;
    }
}
