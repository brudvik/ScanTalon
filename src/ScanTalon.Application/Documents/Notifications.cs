using MediatR;

namespace ScanTalon.Application.Documents;

/// <summary>Published whenever the document's pages or their order change. Read the new state with <see cref="Queries.GetDocumentQuery"/>.</summary>
/// <remarks>
/// The notification carries no data on purpose: handlers may publish it from a background thread
/// while other changes follow, so receivers always query the current state instead of trusting a
/// snapshot. Receivers that update the UI must marshal to the UI thread themselves.
/// </remarks>
public sealed record DocumentChangedNotification : INotification
{
    /// <summary>The shared instance; the notification has no state, so one is enough.</summary>
    public static DocumentChangedNotification Instance { get; } = new();
}

/// <summary>Published for every page the scanner delivers during a scan, also for duplex backs that are merged in only at the end.</summary>
/// <param name="PagesScanned">Pages delivered so far in the current scan job, including pages later removed as blank.</param>
public sealed record ScanProgressNotification(int PagesScanned) : INotification;
