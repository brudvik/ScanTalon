using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScanTalon.App.Localization;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.Services;

/// <summary>
/// Everything the app remembers between sessions. Saved as JSON; enums are stored by name so the
/// file stays readable and survives reordering of enum members.
/// </summary>
public sealed class AppSettings
{
    /// <summary>The eSCL base address of the last used scanner, e.g. <c>http://192.168.1.50/eSCL/</c>.</summary>
    public string? ScannerAddress { get; set; }

    /// <summary>The name to show for that scanner before it has been reached again.</summary>
    public string? ScannerName { get; set; }

    /// <summary>Last chosen source: glass or feeder.</summary>
    public ScanSource Source { get; set; } = ScanSource.Platen;

    /// <summary>Last chosen color mode.</summary>
    public ColorMode ColorMode { get; set; } = ColorMode.Color;

    /// <summary>Last chosen resolution in dpi. 300 dpi is the sweet spot for documents and OCR.</summary>
    public int Resolution { get; set; } = 300;

    /// <summary>Last chosen content type, which lets the scanner tune its image processing.</summary>
    public ScanIntent Intent { get; set; } = ScanIntent.Document;

    /// <summary>Key of the last chosen size option (a paper name or "full"); see <c>SizeOption</c>.</summary>
    public string PaperSize { get; set; } = "A4";

    /// <summary>Whether two-sided scanning was switched on.</summary>
    public bool Duplex { get; set; }

    /// <summary>Whether the back sides come out upside down (stack turned over its short edge).</summary>
    public bool RotateBacks180 { get; set; }

    /// <summary>Straighten crooked pages after scanning. On by default: it only acts on clear, small angles.</summary>
    public bool Straighten { get; set; } = true;

    /// <summary>Remove blank pages when scanning from the feeder. Off by default, so nothing disappears unasked.</summary>
    public bool RemoveBlankPages { get; set; }

    /// <summary>The files saved last, newest first, for File → Recent files.</summary>
    public List<string> RecentFiles { get; set; } = [];

    /// <summary>The author written into saved PDFs; empty for none. (The password is never stored.)</summary>
    public string PdfAuthor { get; set; } = "";

    /// <summary>Turn pages whose text lies upside down or sideways. Off by default (it reads every page).</summary>
    public bool TurnUpright { get; set; }

    /// <summary>Cut the photos on a glass scan out as separate pages. Off by default.</summary>
    public bool CutOutPhotos { get; set; }

    /// <summary>Recognise text when saving, so the PDF is searchable.</summary>
    public bool SearchablePdf { get; set; } = true;

    /// <summary>Language tag for text recognition (e.g. "nb"); null picks Norwegian or the Windows language.</summary>
    public string? OcrLanguage { get; set; }

    /// <summary>The format documents are saved in.</summary>
    public DocumentFormat Format { get; set; } = DocumentFormat.Pdf;

    /// <summary>How much page images are compressed when saving. As scanned by default: nothing is lost unasked.</summary>
    public ImageQuality Quality { get; set; } = ImageQuality.Original;

    /// <summary>The profiles the user saved; the built-in ones are not stored.</summary>
    public List<ScanProfile> Profiles { get; set; } = [];

    /// <summary>Whether, and where, a scanned stack is split into several files when saved.</summary>
    public SplitMode Split { get; set; }

    /// <summary>The file name pattern, e.g. <c>{docdate} {title}</c>; null uses the default.</summary>
    public string? FileNamePattern { get; set; }

    /// <summary>Save straight into <see cref="AutoSaveFolder"/> without the save dialog. Off by default.</summary>
    public bool AutoSave { get; set; }

    /// <summary>The folder for saving without asking; null is the Documents folder.</summary>
    public string? AutoSaveFolder { get; set; }

    /// <summary>Ctrl+Alt+S starts "Scan to folder" from any program. Off by default: it takes a combination other programs may want.</summary>
    public bool GlobalShortcut { get; set; }

    /// <summary>
    /// Where documents are filed by kind or sender, the user's own first; learned ones are added when a
    /// document from a sender is saved in a folder of the user's choice.
    /// </summary>
    public List<ArchiveRule> ArchiveRules { get; set; } = [];

    /// <summary>File saved documents by the archive rules; on by default, as nothing happens without rules.</summary>
    public bool UseArchiveRules { get; set; } = true;

    /// <summary>The first-start guide was shown (or skipped); settings of earlier versions with a scanner count as done.</summary>
    public bool SetupDone { get; set; }

    /// <summary>ScanTalon is offered as a destination on the scanner's own panel ("Scan to computer").</summary>
    public bool ScannerButton { get; set; }

    /// <summary>Write what was read from a document into the PDF's properties.</summary>
    public bool WriteDocumentFacts { get; set; } = true;

    /// <summary>Labels learned per sender from the user's corrections of the document details.</summary>
    public List<FieldHint> FieldHints { get; set; } = [];

    /// <summary>The profiles offered as entries of their own on the scanner's panel, by profile key.</summary>
    public List<string> PanelProfiles { get; set; } = [];

    /// <summary>Bring in the scans that arrive in <see cref="WatchFolder"/> (the scanner's "Scan to network folder").</summary>
    public bool UseWatchFolder { get; set; }

    /// <summary>The folder the scanner saves into, shared on the network; null until chosen.</summary>
    public string? WatchFolder { get; set; }

    /// <summary>Look for new versions on GitHub by itself (see <see cref="UpdateService"/>).</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Closing the window keeps ScanTalon running in the notification area.</summary>
    public bool KeepRunning { get; set; }

    /// <summary>What is done with the files after saving; the header lines are stored encrypted (see <see cref="Secrets"/>).</summary>
    public List<SaveAction> SaveActions { get; set; } = [];

    /// <summary>Whether other programs on this computer may control ScanTalon through the local API.</summary>
    public bool RemoteApi { get; set; }

    /// <summary>The port of the local API, on 127.0.0.1 only.</summary>
    public int RemotePort { get; set; } = 47110;

    /// <summary>The key a program must send to use the local API; stored encrypted (see <see cref="Secrets"/>).</summary>
    public string RemoteKey { get; set; } = "";

    /// <summary>The folder the last document was saved in.</summary>
    public string? SaveFolder { get; set; }

    /// <summary>The user-interface language.</summary>
    public AppLanguage Language { get; set; } = AppLanguage.System;

    /// <summary>Light, dark or following Windows.</summary>
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>How large the main window was last time.</summary>
    public WindowPlacement? Window { get; set; }
}

/// <summary>How large the window was last time, in device-independent pixels.</summary>
/// <remarks>
/// Only the size is kept: the window always opens centered on the main screen. Settings files from
/// earlier versions also hold Left and Top; the JSON reader ignores them.
/// </remarks>
/// <param name="Width">Width of the restored (not maximized) window.</param>
/// <param name="Height">Height of the restored window.</param>
/// <param name="Maximized">Whether the window was maximized.</param>
public sealed record WindowPlacement(double Width, double Height, bool Maximized);

/// <summary>
/// Remembers the user's choices in <c>%LOCALAPPDATA%\ScanTalon\settings.json</c>.
/// </summary>
/// <remarks>
/// The settings are loaded once and shared: every view model changes the same <see cref="Settings"/>
/// object, and <see cref="Save"/> writes it when the window closes. Problems reading or writing the
/// file are not worth interrupting the user for, so they fall back to defaults or are skipped.
/// </remarks>
public sealed class SettingsStore
{
    /// <summary>The app's own folder for settings, log and scanned pages.</summary>
    public static string AppDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanTalon");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path = Path.Combine(AppDataFolder, "settings.json");
    private AppSettings? _settings;

    /// <summary>The settings, read from disk the first time they are asked for.</summary>
    public AppSettings Settings => _settings ??= Load();

    /// <summary>Writes the settings to disk.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            File.WriteAllText(_path, JsonSerializer.Serialize(Settings, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing remembered settings is not worth interrupting the user for.
        }
    }

    private AppSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // A damaged or unreadable file: start from defaults rather than refuse to start.
            return new AppSettings();
        }
    }
}
