using MediatR;

namespace ScanTalon.Application.Documents;

/// <summary>Published whenever the document's pages or their order change. Read the new state with <see cref="Queries.GetDocumentQuery"/>.</summary>
public sealed record DocumentChangedNotification : INotification
{
    public static DocumentChangedNotification Instance { get; } = new();
}

/// <summary>Published for every page the scanner delivers during a scan, also for duplex backs that are merged in only at the end.</summary>
public sealed record ScanProgressNotification(int PagesScanned) : INotification;
