namespace ScanTalon.Application.Abstractions;

/// <summary>
/// Offers ScanTalon as a destination on a network scanner's own panel ("Scan to computer"), so a scan
/// can be started standing at the scanner.
/// </summary>
/// <remarks>
/// Every computer that offers itself appears on the panel under its own name; the scanner tells only
/// the one the user picks. The offer lasts until the returned handle is disposed (it is renewed in the
/// background meanwhile), so a computer that is shut down disappears from the panel.
/// </remarks>
public interface IScannerPanel
{
    /// <summary>Puts ScanTalon on the panel of the scanner at <paramref name="host"/>.</summary>
    /// <param name="host">The scanner's host name or IP address, as in its eSCL address.</param>
    /// <param name="displayName">The name shown on the panel, e.g. "ScanTalon (OFFICE-PC)".</param>
    /// <param name="pressed">Called (on a background thread) each time the user picks this computer on the panel.</param>
    /// <param name="cancellationToken">Cancels setting up the offer.</param>
    /// <returns>A handle that takes ScanTalon off the panel again when disposed.</returns>
    /// <exception cref="Domain.DomainException">
    /// <see cref="Domain.ErrorCode.ScannerPanelNotSupported"/> when the scanner does not offer "Scan to
    /// computer" (WS-Scan), or <see cref="Domain.ErrorCode.ScannerUnreachable"/> when it does not answer.
    /// </exception>
    Task<IAsyncDisposable> OfferAsync(string host, string displayName, Func<Task> pressed, CancellationToken cancellationToken);
}
