namespace ScanTalon.Application.Abstractions;

/// <summary>A page as written to the recovery journal.</summary>
/// <param name="ImagePath">The image file.</param>
/// <param name="Resolution">Dots per inch.</param>
/// <param name="Rotation">Quarter turns in degrees.</param>
public sealed record JournalPage(string ImagePath, int Resolution, int Rotation);

/// <summary>Pages left behind by an earlier run that ended without tidying up (a crash, a power cut).</summary>
/// <param name="Id">Identifies the left-behind session for <see cref="ISessionJournal.Adopt"/> and <see cref="ISessionJournal.Discard"/>.</param>
/// <param name="PageCount">How many pages can be restored.</param>
/// <param name="LastChanged">When the pages were last changed, to tell the user which session it was.</param>
public sealed record RecoverableSession(string Id, int PageCount, DateTime LastChanged);

/// <summary>
/// Keeps a list of the document's pages next to their images, so the pages of a run that crashed can
/// be restored the next time the app starts.
/// </summary>
/// <remarks>
/// A clean exit removes the images together with the list, so nothing is offered after a normal close;
/// the app asks about unsaved pages before closing.
/// </remarks>
public interface ISessionJournal
{
    /// <summary>Writes the current pages; called after every change.</summary>
    /// <param name="pages">The pages, in order.</param>
    void Write(IReadOnlyList<JournalPage> pages);

    /// <summary>The left-behind sessions with pages that still exist, newest first.</summary>
    IReadOnlyList<RecoverableSession> FindRecoverable();

    /// <summary>Moves a left-behind session's images into this run and returns its pages.</summary>
    /// <param name="id">The session.</param>
    /// <returns>The pages with their new image paths, in order; images that are gone are left out.</returns>
    IReadOnlyList<JournalPage> Adopt(string id);

    /// <summary>Deletes a left-behind session's images.</summary>
    /// <param name="id">The session.</param>
    void Discard(string id);
}
