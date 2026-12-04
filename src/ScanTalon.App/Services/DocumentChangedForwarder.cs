using CommunityToolkit.Mvvm.Messaging;
using ScanTalon.Application.Documents;
using MediatR;

namespace ScanTalon.App.Services;

public sealed record DocumentChangedMessage;

/// <summary>Bridges the MediatR notification to the UI's messenger, so view models do not depend on MediatR handlers.</summary>
internal sealed class DocumentChangedForwarder : INotificationHandler<DocumentChangedNotification>
{
    public Task Handle(DocumentChangedNotification notification, CancellationToken cancellationToken)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            WeakReferenceMessenger.Default.Send(new DocumentChangedMessage()));
        return Task.CompletedTask;
    }
}
