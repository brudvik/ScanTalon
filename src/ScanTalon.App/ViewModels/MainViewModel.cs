using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using ScanTalon.App.Localization;
using ScanTalon.App.Services;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using ScanTalon.Infrastructure.Wia;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

/// <summary>
/// The view model behind the main window: connecting to a scanner, choosing settings, scanning,
/// arranging the pages and saving them as a PDF.
/// </summary>
/// <remarks>
/// <para>
/// The class is split into partial files by feature, each small enough to read in one go:
/// </para>
/// <list type="bullet">
///   <item><c>MainViewModel.cs</c> – construction, start-up, language changes, settings.</item>
///   <item><c>MainViewModel.Scanner.cs</c> – finding scanners, connecting, status.</item>
///   <item><c>MainViewModel.Options.cs</c> – source, size, color, resolution, content, duplex.</item>
///   <item><c>MainViewModel.PostProcessing.cs</c> – straightening, blank pages, text recognition.</item>
///   <item><c>MainViewModel.Preview.cs</c> – preview of the glass and the marked area.</item>
///   <item><c>MainViewModel.Scanning.cs</c> – the scan commands and cancelling.</item>
///   <item><c>MainViewModel.Pages.cs</c> – the page list and page commands.</item>
///   <item><c>MainViewModel.Document.cs</c> – new document and saving.</item>
///   <item><c>MainViewModel.Output.cs</c> – format, image quality and the size estimate.</item>
///   <item><c>MainViewModel.Naming.cs</c> – file name pattern and saving without asking.</item>
///   <item><c>MainViewModel.Splitting.cs</c> – splitting a stack into several files.</item>
///   <item><c>MainViewModel.Undo.cs</c> – undo and redo.</item>
///   <item><c>MainViewModel.Cleanup.cs</c> – white paper, black and white, and selecting every page.</item>
///   <item><c>MainViewModel.PdfDetails.cs</c> – title, author and password of a saved PDF.</item>
///   <item><c>MainViewModel.Share.cs</c> – sending by e-mail and printing.</item>
///   <item><c>MainViewModel.Recent.cs</c> – the recently saved files in the File menu.</item>
///   <item><c>MainViewModel.Text.cs</c> – copying the recognised text, or saving it as a .txt file.</item>
///   <item><c>MainViewModel.Upright.cs</c> – turning pages whose text is upside down or sideways.</item>
///   <item><c>MainViewModel.Recovery.cs</c> – restoring the pages of a run that crashed.</item>
///   <item><c>MainViewModel.Profiles.cs</c> – scan profiles ("Document", "Receipt", "Photo" and the user's own).</item>
///   <item><c>MainViewModel.Photos.cs</c> – cutting photos on the glass out as separate pages.</item>
///   <item><c>MainViewModel.Import.cs</c> – importing pictures and PDFs, and adding to an existing PDF.</item>
///   <item><c>MainViewModel.Busy.cs</c> – the busy state and the message bar.</item>
///   <item><c>MainViewModel.Status.cs</c> – the settings summary in the status bar, and the Help menu.</item>
///   <item><c>MainViewModel.Search.cs</c> – searching the pages' text.</item>
///   <item><c>MainViewModel.Marking.cs</c> – cropping and erasing a marked part of a page.</item>
///   <item><c>MainViewModel.ScanToFolder.cs</c> – "Scan to folder" and the global shortcut.</item>
///   <item><c>MainViewModel.ScannerButton.cs</c> – starting a scan from the scanner's own panel.</item>
///   <item><c>MainViewModel.WatchFolder.cs</c> – bringing in scans the scanner saves in a watched folder.</item>
///   <item><c>MainViewModel.Payment.cs</c> – correcting the document details, and copying them for payment.</item>
///   <item><c>MainViewModel.Background.cs</c> – running in the notification area, and starting with Windows.</item>
///   <item><c>MainViewModel.Insights.cs</c> – reading the text ahead, and the document details.</item>
///   <item><c>MainViewModel.Archive.cs</c> – filing saved documents by the archive rules.</item>
///   <item><c>MainViewModel.MessageActions.cs</c> – "Undo" and "Try again" in the message bar.</item>
/// </list>
/// <para>
/// All work goes through MediatR (<see cref="ISender"/>); the view model holds no scanning or
/// document logic of its own. The document lives in the application layer, and the view model mirrors
/// it whenever a <see cref="DocumentChangedMessage"/> arrives.
/// </para>
/// <para>
/// Texts built in code are produced on demand (computed properties or stored <see cref="Func{TResult}"/>s)
/// rather than stored as strings, so a language change only has to ask every binding to read again.
/// </para>
/// </remarks>
public sealed partial class MainViewModel : ObservableObject,
    IRecipient<DocumentChangedMessage>, IRecipient<ScanProgressMessage>, IRecipient<ExportProgressMessage>
{
    private readonly ISender _mediator;
    private readonly SettingsStore _settingsStore;
    private readonly IDialogService _dialogs;
    private readonly IMailService _mail;
    private readonly IPrintService _printer;
    private readonly ScanTalon.Application.Abstractions.IScannerPanel _scannerPanel;
    private readonly ScanTalon.Application.Documents.Actions.SaveActionQueue _saveActionQueue;
    private readonly ScanTalon.Application.Documents.Actions.SaveActionLog _saveActionLog;
    private readonly ILogger<MainViewModel> _logger;
    private readonly UpdateService _updates;
    private readonly ScanTalon.Application.Abstractions.IFolderInbox _inbox;

    /// <summary>The shared settings; changed directly as the user picks options and saved when the window closes.</summary>
    private readonly AppSettings _settings;

    /// <summary>Polls the scanner status every few seconds so "paper in the feeder" and "busy" stay current.</summary>
    private readonly DispatcherTimer _statusTimer;

    /// <summary>Creates the view model; nothing talks to the scanner until <see cref="InitializeAsync"/>.</summary>
    public MainViewModel(
        ISender mediator,
        SettingsStore settingsStore,
        IDialogService dialogs,
        IMailService mail,
        IPrintService printer,
        ScanTalon.Application.Abstractions.IScannerPanel scannerPanel,
        ScanTalon.Application.Documents.Actions.SaveActionQueue saveActionQueue,
        ScanTalon.Application.Documents.Actions.SaveActionLog saveActionLog,
        AppearanceViewModel appearance,
        UpdateService updates,
        ScanTalon.Application.Abstractions.IFolderInbox inbox,
        ILogger<MainViewModel> logger)
    {
        _updates = updates;
        _inbox = inbox;
        _mediator = mediator;
        _settingsStore = settingsStore;
        _dialogs = dialogs;
        _mail = mail;
        _printer = printer;
        _scannerPanel = scannerPanel;
        _saveActionQueue = saveActionQueue;
        _saveActionLog = saveActionLog;
        _logger = logger;
        _settings = settingsStore.Settings;
        Appearance = appearance;

        IsDuplex = _settings.Duplex;
        RotateBacks180 = _settings.RotateBacks180;
        Straighten = _settings.Straighten;
        RemoveBlankPages = _settings.RemoveBlankPages;
        CutOutPhotos = _settings.CutOutPhotos;
        SearchablePdf = _settings.SearchablePdf;
        TurnUpright = _settings.TurnUpright;
        PdfAuthor = _settings.PdfAuthor;
        UseGlobalShortcut = _settings.GlobalShortcut;
        UseArchiveRules = _settings.UseArchiveRules;
        WriteDocumentFacts = _settings.WriteDocumentFacts;
        LoadBackgroundOptions();
        // No scanner is chosen yet, so this offers nothing; choosing the scanner at start-up makes the offer.
        UseScannerButton = _settings.ScannerButton;
        LoadOutputSettings();
        LoadNamingSettings();
        LoadSplitSettings();
        InitializeProfiles();
        LoadRecentFiles();

        WeakReferenceMessenger.Default.RegisterAll(this);
        // Both live as long as the app, so this subscription cannot leak.
        Localizer.Instance.LanguageChanged += (_, _) => OnLanguageChanged();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _statusTimer.Tick += async (_, _) => await PollStatusAsync();
    }

    /// <summary>Language and theme choices, shown in the View menu.</summary>
    public AppearanceViewModel Appearance { get; }

    /// <summary>
    /// Called once the window is shown: mirrors the document, finds the text-recognition languages,
    /// reconnects to the scanner used last time and searches the network for others.
    /// </summary>
    public async Task InitializeAsync()
    {
        await RefreshDocumentAsync();
        // Listening from the start, so GET /status answers while the recovery question waits; a scan waits for start-up.
        StartLocalApi();
        await OfferRecoveryAsync();
        await LoadOcrLanguagesAsync();
        // Not awaited: what waited from the last run is handed on while the network is searched for scanners.
        _ = StartActionQueueAsync();
        StartUpdateChecks();

        // A network scanner is remembered by its eSCL address, a Windows scanner by its wia: address.
        if (WiaAddress.TryParse(_settings.ScannerAddress, out var saved) || ScannerAddress.TryParse(_settings.ScannerAddress, out saved))
        {
            var known = new ScannerInfo(_settings.ScannerName ?? saved.Host, saved);
            Scanners.Add(known);
            SelectedScanner = known; // connects
        }

        // The first time, the guide is shown while the network is searched, so found scanners appear in it.
        var search = RefreshScannersAsync();
        if (!_settings.SetupDone && _settings.ScannerAddress is null) await _dialogs.ShowSetupAsync(this);
        _settings.SetupDone = true;
        await search;
        _statusTimer.Start();
        _ready.TrySetResult();
        StartWatchingAtStart();
    }

    /// <summary>
    /// Makes every binding read its value again, so texts built in code (status, headers, messages)
    /// appear in the new language. Combo box items follow by themselves (see <see cref="IOption"/>).
    /// </summary>
    private void OnLanguageChanged() => OnPropertyChanged(string.Empty);

    /// <summary>True when there are scanned pages that have not been saved as a PDF yet.</summary>
    public bool HasUnsavedPages => Pages.Count > 0 && _changes != _savedChanges;

    /// <summary>How large the window was last time; read and written by the window itself.</summary>
    public WindowPlacement? WindowPlacement
    {
        get => _settings.Window;
        set => _settings.Window = value;
    }

    /// <summary>Shows the first-start guide again (Help menu).</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task ShowSetupAsync()
    {
        await _dialogs.ShowSetupAsync(this);
        if (Scanners.Count == 0) await RefreshScannersAsync();
    }

    /// <summary>Writes the remembered choices to disk.</summary>
    public void SaveSettings() => _settingsStore.Save();
}
