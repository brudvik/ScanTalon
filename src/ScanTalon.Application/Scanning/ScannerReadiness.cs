using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Application.Scanning;

/// <summary>The check every scan command makes before it starts a job.</summary>
/// <remarks>
/// Checking first gives the user a clear message (feeder empty, scanner busy) instead of a failed
/// job creation or a job that ends without pages.
/// </remarks>
internal static class ScannerReadiness
{
    /// <summary>
    /// Waits briefly for the scanner to be idle (some scanners keep a finished job "Processing" for a few seconds)
    /// and checks that the feeder has paper when it is needed.
    /// </summary>
    /// <param name="scanner">The scanner client.</param>
    /// <param name="scannerUri">The scanner's eSCL root.</param>
    /// <param name="source">The source about to be used; only the feeder needs paper to be detected.</param>
    /// <param name="cancellationToken">Stops the waiting.</param>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScannerNotReady"/> when the scanner is down or stopped (e.g. a jam),
    /// <see cref="ErrorCode.ScannerBusy"/> when it is still processing after the wait, or
    /// <see cref="ErrorCode.FeederEmpty"/> when the feeder is needed but empty.
    /// </exception>
    /// <remarks>
    /// <see cref="ScannerState.Testing"/> and <see cref="ScannerState.Unknown"/> are let through: the
    /// scan job itself will tell whether the scanner can work, and blocking on a state this app does
    /// not understand would lock the user out for no reason.
    /// </remarks>
    public static async Task EnsureReadyAsync(this IScannerClient scanner, Uri scannerUri, ScanSource source, CancellationToken cancellationToken)
    {
        // 15 s covers the after-job "Processing" period with margin; a scanner busy longer than
        // that is really doing something else (copying, another computer scanning).
        var deadline = DateTime.UtcNow.AddSeconds(15);
        ScannerStatus status;
        while (true)
        {
            status = await scanner.GetStatusAsync(scannerUri, cancellationToken);
            if (status.State is not ScannerState.Processing || DateTime.UtcNow > deadline) break;
            await Task.Delay(500, cancellationToken);
        }

        switch (status.State)
        {
            case ScannerState.Down or ScannerState.Stopped:
                throw new DomainException(ErrorCode.ScannerNotReady);
            case ScannerState.Processing:
                throw new DomainException(ErrorCode.ScannerBusy);
        }

        if (source == ScanSource.Feeder && !status.FeederLoaded)
            throw new DomainException(ErrorCode.FeederEmpty);
    }
}
