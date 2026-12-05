namespace ScanTalon.Application.Abstractions;

/// <summary>One entry of this computer on a scanner's panel.</summary>
/// <param name="Key">Tells the app which entry was picked, e.g. the profile it scans with; empty for the plain entry.</param>
/// <param name="DisplayName">The name shown on the panel, e.g. "Receipt - OFFICE-PC".</param>
public sealed record PanelDestination(string Key, string DisplayName);

/// <summary>
/// Offers ScanTalon as a destination on a network scanner's own panel ("Scan to computer"), so a scan
/// can be started standing at the scanner.
/// </summary>
/// <remarks>
/// Every computer that offers itself appears on the panel under its own name; the scanner tells only
/// the one the user picks. The offer lasts until the returned handle is disposed (it is renewed in the
/// background meanwhile), so a computer that is shut down disappears from the panel. A computer may
/// offer several entries, one per kind of scan, in one subscription.
/// </remarks>
public interface IScannerPanel
{
    /// <summary>Puts ScanTalon's entries on the panel of the scanner at <paramref name="host"/>.</summary>
    /// <param name="host">The scanner's host name or IP address, as in its eSCL address.</param>
    /// <param name="destinations">The entries, at least one.</param>
    /// <param name="pressed">Called (on a background thread) with the entry's key each time the user picks one on the panel.</param>
    /// <param name="cancellationToken">Cancels setting up the offer.</param>
    /// <returns>A handle that takes ScanTalon off the panel again when disposed.</returns>
    /// <exception cref="Domain.DomainException">
    /// <see cref="Domain.ErrorCode.ScannerPanelNotSupported"/> when the scanner does not offer "Scan to
    /// computer" (WS-Scan), or <see cref="Domain.ErrorCode.ScannerUnreachable"/> when it does not answer.
    /// </exception>
    Task<IAsyncDisposable> OfferAsync(string host, IReadOnlyList<PanelDestination> destinations, Func<string, Task> pressed, CancellationToken cancellationToken);
}
