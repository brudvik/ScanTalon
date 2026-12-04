using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Application.Scanning;

internal static class ScannerReadiness
{
    /// <summary>
    /// Waits briefly for the scanner to be idle (some scanners keep a finished job "Processing" for a few seconds)
    /// and checks that the feeder has paper when it is needed.
    /// </summary>
    public static async Task EnsureReadyAsync(this IScannerClient scanner, Uri scannerUri, ScanSource source, CancellationToken cancellationToken)
    {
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
                throw new DomainException("Skanneren er ikke klar. Sjekk skjermen på skriveren.");
            case ScannerState.Processing:
                throw new DomainException("Skanneren er opptatt med en annen jobb. Prøv igjen om litt.");
        }

        if (source == ScanSource.Feeder && !status.FeederLoaded)
            throw new DomainException("Dokumentmateren er tom. Legg arkene i materen med forsiden opp.");
    }
}
