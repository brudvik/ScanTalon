using MediatR;

namespace ScanTalon.Application.Documents;

/// <summary>Published whenever the document's pages or their order change. Read the new state with <see cref="Queries.GetDocumentQuery"/>.</summary>
public sealed record DocumentChangedNotification : INotification
{
    public static DocumentChangedNotification Instance { get; } = new();
}
