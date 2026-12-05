namespace ScanTalon.Domain;

/// <summary>
/// Every error the user can be told about, across all layers.
/// </summary>
/// <remarks>
/// Errors are identified by code rather than by text so that the core of the application stays
/// language neutral: the user interface looks up the text for a code in its own resources
/// (key <c>Error_&lt;Code&gt;</c>, e.g. <c>Error_FeederEmpty</c>) in the language the user chose,
/// and fills in <see cref="DomainException.Arguments"/> as <c>{0}</c>, <c>{1}</c>, ….
/// A unit test checks that every code has a text in every supported language.
/// </remarks>
public enum ErrorCode
{
    // ── Document ───────────────────────────────────────────────────────────

    /// <summary>The page was deleted while a command about it was on its way.</summary>
    PageNotFound,

    /// <summary>Pages turn only in quarter turns (90°, 180°, 270°).</summary>
    RotationNotRightAngle,

    /// <summary>Back sides were scanned without first scanning the front sides.</summary>
    ScanFrontsFirst,

    /// <summary>A duplex front was added while no duplex scan was in progress.</summary>
    DuplexNotStarted,

    /// <summary>The back-side scan delivered no pages.</summary>
    NoBacksScanned,

    /// <summary>Duplex scanning was asked for from the glass, which cannot turn the paper.</summary>
    DuplexNeedsFeeder,

    /// <summary>A one-pass two-sided scan was asked for, but the scanner's feeder scans one side only.</summary>
    DuplexNotSupported,

    /// <summary>Export was asked for without a file name.</summary>
    SaveLocationMissing,

    /// <summary>Export was asked for while the document has no pages.</summary>
    DocumentEmpty,

    /// <summary>A PDF to add pages to, or to import, is password protected or damaged. Argument {0}: the file name.</summary>
    PdfCannotBeOpened,

    /// <summary>A file to import is not a picture or PDF the app can read. Argument {0}: the file name.</summary>
    FileNotSupported,

    /// <summary>A page was to be cropped or erased with an area off the page or too small (see <see cref="Documents.PageArea.IsValid"/>).</summary>
    PageAreaInvalid,

    // ── Scanner ────────────────────────────────────────────────────────────

    /// <summary>The scanner has no flatbed glass (needed for preview and platen scans).</summary>
    NoPlaten,

    /// <summary>The scanner has no automatic document feeder.</summary>
    NoFeeder,

    /// <summary>A platen job ended without an image.</summary>
    NoImageReceived,

    /// <summary>A feeder job ended without any page; usually the paper is not inserted properly.</summary>
    NoPagesFromFeeder,

    /// <summary>The feeder is empty.</summary>
    FeederEmpty,

    /// <summary>The scanner reports a state other than idle or busy (e.g. an error shown on its panel).</summary>
    ScannerNotReady,

    /// <summary>The scanner is busy with another job (perhaps copying, or another computer scanning).</summary>
    ScannerBusy,

    /// <summary>The scanner refused the scan settings. Argument {0}: the HTTP status code.</summary>
    SettingsRejected,

    /// <summary>
    /// A scanner reached through its Windows driver refused the settings, or would scan at another
    /// resolution than asked for (which would give the pages the wrong size).
    /// </summary>
    SettingsNotSupported,

    /// <summary>A page took longer than the scanner is allowed to take.</summary>
    ScannerTimedOut,

    /// <summary>The scanner stopped in the middle of a job; usually a paper jam.</summary>
    ScannerStopped,

    /// <summary>The scanner answered something the eSCL protocol does not allow. Argument {0}: the HTTP status code.</summary>
    UnexpectedResponse,

    /// <summary>No network connection to the scanner. Arguments {0}: host, {1}: technical detail.</summary>
    ScannerUnreachable,

    /// <summary>The scanner accepted the connection but did not answer in time. Argument {0}: host.</summary>
    ScannerNoAnswer,

    /// <summary>
    /// A scanner reached through its Windows driver (USB, or a network scanner installed in Windows) is
    /// switched off, unplugged or no longer installed.
    /// </summary>
    ScannerDisconnected,

    /// <summary>
    /// The scanner does not offer "Scan to computer" from its panel (WS-Scan), so ScanTalon cannot appear
    /// there. Argument {0}: host.
    /// </summary>
    ScannerPanelNotSupported,

    /// <summary>
    /// Something to do after saving (a program, an HTTP call, a copy) failed; the file itself is saved.
    /// Argument {0}: the action's name; {1}: what went wrong, as the program or server said it.
    /// </summary>
    SaveActionFailed,

    /// <summary>
    /// The receiver of an action after saving could not be reached for now (no network, a server that is
    /// down or busy, a network folder that is gone), so trying again later may work. Arguments as for
    /// <see cref="SaveActionFailed"/>.
    /// </summary>
    SaveActionUnavailable,

    // ── Text recognition ───────────────────────────────────────────────────

    /// <summary>The Windows OCR language pack is not installed. Argument {0}: the language tag.</summary>
    OcrLanguageMissing
}
