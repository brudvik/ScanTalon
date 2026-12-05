using CommunityToolkit.Mvvm.Messaging;
using ScanTalon.Application.Documents;
using ScanTalon.Application.Documents.Commands;
using MediatR;

namespace ScanTalon.App.Services;

/// <summary>The document changed (pages added, moved, rotated, removed or replaced).</summary>
public sealed record DocumentChangedMessage;

/// <summary>A page arrived during a scan.</summary>
/// <param name="PagesScanned">Pages received so far in this scan.</param>
public sealed record ScanProgressMessage(int PagesScanned);

/// <summary>Slow work started on a page while saving: reading its text, or checking it for a separator sheet.</summary>
/// <param name="Page">The page being processed, from 1.</param>
/// <param name="PageCount">Pages to process.</param>
/// <param name="Stage">What is being done.</param>
public sealed record ExportProgressMessage(int Page, int PageCount, ExportStage Stage);

/// <summary>
/// Bridges MediatR notifications from the application layer to the UI's messenger, on the UI thread.
/// </summary>
/// <remarks>
/// Handlers publish notifications on whatever thread they run on (often a thread-pool thread in the
/// middle of a scan). This class re-sends them as messenger messages through the dispatcher, so view
/// models receive them on the UI thread and need not know about MediatR handlers at all.
/// <c>BeginInvoke</c> rather than <c>Invoke</c>, so a scan never waits for the UI to redraw.
/// </remarks>
internal sealed class NotificationForwarder :
    INotificationHandler<DocumentChangedNotification>,
    INotificationHandler<ScanProgressNotification>,
    INotificationHandler<ExportProgressNotification>
{
    /// <summary>Forwards a document change.</summary>
    public Task Handle(DocumentChangedNotification notification, CancellationToken cancellationToken) =>
        Send(new DocumentChangedMessage());

    /// <summary>Forwards scan progress.</summary>
    public Task Handle(ScanProgressNotification notification, CancellationToken cancellationToken) =>
        Send(new ScanProgressMessage(notification.PagesScanned));

    /// <summary>Forwards text-recognition progress.</summary>
    public Task Handle(ExportProgressNotification notification, CancellationToken cancellationToken) =>
        Send(new ExportProgressMessage(notification.Page, notification.PageCount, notification.Stage));

    private static Task Send<TMessage>(TMessage message) where TMessage : class
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => WeakReferenceMessenger.Default.Send(message));
        return Task.CompletedTask;
    }
}
