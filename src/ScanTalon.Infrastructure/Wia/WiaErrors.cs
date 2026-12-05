using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Infrastructure.Wia;

/// <summary>
/// Turns the error codes of the Windows scanner service (WIA) into the app's <see cref="ErrorCode"/>s,
/// so a USB scanner with an empty feeder or a paper jam gets the same clear message as a network scanner.
/// </summary>
/// <remarks>
/// WIA reports problems as COM exceptions whose HRESULT carries one of the <c>WIA_ERROR_*</c> codes from
/// wia_lh.h (facility 0x21). Codes not listed here are left alone: they are unexpected and are better
/// logged and shown with their technical message than disguised as something they are not.
/// </remarks>
internal static class WiaErrors
{
    private const int General = unchecked((int)0x80210001);
    private const int PaperJam = unchecked((int)0x80210002);
    private const int PaperEmpty = unchecked((int)0x80210003);
    private const int PaperProblem = unchecked((int)0x80210004);
    private const int Offline = unchecked((int)0x80210005);
    private const int Busy = unchecked((int)0x80210006);
    private const int WarmingUp = unchecked((int)0x80210007);
    private const int UserIntervention = unchecked((int)0x80210008);
    private const int DeviceCommunication = unchecked((int)0x8021000A);
    private const int DeviceLocked = unchecked((int)0x8021000D);
    private const int NoDeviceAvailable = unchecked((int)0x80210015);
    private const int CoverOpen = unchecked((int)0x80210016);
    private const int LampOff = unchecked((int)0x80210017);

    /// <summary>The domain error for a failed WIA call, or null when the error is not a known WIA condition.</summary>
    /// <param name="error">What the scan or the device call threw.</param>
    /// <param name="source">The source that was used; an empty feeder and an empty glass mean different things.</param>
    public static DomainException? Translate(Exception error, ScanSource source) => error.HResult switch
    {
        PaperEmpty => new DomainException(source == ScanSource.Feeder ? ErrorCode.FeederEmpty : ErrorCode.NoImageReceived),
        PaperJam or PaperProblem => new DomainException(ErrorCode.ScannerStopped),
        Busy or WarmingUp or DeviceLocked => new DomainException(ErrorCode.ScannerBusy),
        Offline or DeviceCommunication or NoDeviceAvailable => new DomainException(ErrorCode.ScannerDisconnected),
        CoverOpen or LampOff or UserIntervention or General => new DomainException(ErrorCode.ScannerNotReady),
        _ => null
    };
}
