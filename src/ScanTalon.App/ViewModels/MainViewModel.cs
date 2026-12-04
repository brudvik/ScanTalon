using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ScanTalon.App.Services;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Application.Scanning.Commands;
using ScanTalon.Application.Scanning.Queries;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using MediatR;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Controls;

namespace ScanTalon.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IRecipient<DocumentChangedMessage>, IRecipient<ScanProgressMessage>, IRecipient<ExportProgressMessage>
{
    private readonly ISender _mediator;
    private readonly SettingsStore _settingsStore;
    private readonly IDialogService _dialogs;
    private readonly ILogger<MainViewModel> _logger;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _statusTimer;
    private CancellationTokenSource? _cts;
    private bool _isUpdatingOptions;
    private bool _hasUnsavedPages;

    public MainViewModel(ISender mediator, SettingsStore settingsStore, IDialogService dialogs, ILogger<MainViewModel> logger)
    {
        _mediator = mediator;
        _settingsStore = settingsStore;
        _dialogs = dialogs;
        _logger = logger;
        _settings = settingsStore.Load();
        IsDuplex = _settings.Duplex;
        RotateBacks180 = _settings.RotateBacks180;
        Straighten = _settings.Straighten;
        RemoveBlankPages = _settings.RemoveBlankPages;
        SearchablePdf = _settings.SearchablePdf;

        WeakReferenceMessenger.Default.RegisterAll(this);
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _statusTimer.Tick += async (_, _) => await RefreshStatusAsync();
    }

    // ── Scanner ────────────────────────────────────────────────────────────

    public ObservableCollection<ScannerInfo> Scanners { get; } = [];

    [ObservableProperty]
    public partial ScannerInfo? SelectedScanner { get; set; }

    [ObservableProperty]
    public partial string ManualAddress { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand))]
    public partial ScannerCapabilities? Capabilities { get; set; }

    [ObservableProperty]
    public partial string ScannerStatusText { get; set; } = "Ikke tilkoblet";

    [ObservableProperty]
    public partial bool IsScannerReady { get; set; }

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    // ── Settings ───────────────────────────────────────────────────────────

    public ObservableCollection<Option<ScanSource>> Sources { get; } = [];
    public ObservableCollection<Option<ColorMode>> ColorModes { get; } = [];
    public ObservableCollection<Option<int>> Resolutions { get; } = [];
    public ObservableCollection<SizeOption> Sizes { get; } = [];

    public IReadOnlyList<Option<ScanIntent>> Intents { get; } =
    [
        new("Dokument", ScanIntent.Document),
        new("Tekst og bilder", ScanIntent.TextAndGraphic),
        new("Foto", ScanIntent.Photo)
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFeeder), nameof(IsPlaten))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand))]
    public partial Option<ScanSource>? SelectedSource { get; set; }

    [ObservableProperty]
    public partial Option<ColorMode>? SelectedColorMode { get; set; }

    [ObservableProperty]
    public partial Option<int>? SelectedResolution { get; set; }

    [ObservableProperty]
    public partial Option<ScanIntent>? SelectedIntent { get; set; }

    [ObservableProperty]
    public partial SizeOption? SelectedSize { get; set; }

    public bool IsFeeder => SelectedSource?.Value == ScanSource.Feeder;

    public bool IsPlaten => SelectedSource?.Value == ScanSource.Platen;

    // ── Duplex ─────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand))]
    public partial bool IsDuplex { get; set; }

    [ObservableProperty]
    public partial bool RotateBacks180 { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanBacksCommand), nameof(CancelDuplexCommand))]
    public partial bool IsAwaitingBacks { get; set; }

    [ObservableProperty]
    public partial int PendingFronts { get; set; }

    // ── Post-processing ────────────────────────────────────────────────────

    [ObservableProperty]
    public partial bool Straighten { get; set; }

    [ObservableProperty]
    public partial bool RemoveBlankPages { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOcrLanguage))]
    public partial bool SearchablePdf { get; set; }

    public ObservableCollection<OcrLanguage> OcrLanguages { get; } = [];

    [ObservableProperty]
    public partial OcrLanguage? SelectedOcrLanguage { get; set; }

    public bool HasOcr => OcrLanguages.Count > 0;

    public bool ShowOcrLanguage => SearchablePdf && OcrLanguages.Count > 1;

    partial void OnStraightenChanged(bool value) => _settings.Straighten = value;

    partial void OnRemoveBlankPagesChanged(bool value) => _settings.RemoveBlankPages = value;

    partial void OnSearchablePdfChanged(bool value) => _settings.SearchablePdf = value;

    partial void OnSelectedOcrLanguageChanged(OcrLanguage? value)
    {
        if (value is not null) _settings.OcrLanguage = value.Tag;
    }

    private async Task LoadOcrLanguagesAsync()
    {
        try
        {
            var result = await _mediator.Send(new GetOcrLanguagesQuery());
            foreach (var language in result.Languages) OcrLanguages.Add(language);
            SelectedOcrLanguage = OcrLanguages.FirstOrDefault(l => l.Tag == _settings.OcrLanguage) ?? result.Default;
        }
        catch (Exception ex)
        {
            // Without OCR the PDF is still saved, just not searchable.
            _logger.LogWarning(ex, "Fant ikke tekstgjenkjenning i Windows");
        }
        if (!HasOcr) SearchablePdf = false;
        OnPropertyChanged(nameof(HasOcr));
        OnPropertyChanged(nameof(ShowOcrLanguage));
    }

    // Photos have no text lines to measure the angle by, so they are left as they are.
    private ScanOptions CurrentScanOptions() => new(
        RemoveBlankPages: RemoveBlankPages && IsFeeder,
        Straighten: Straighten && SelectedIntent?.Value != ScanIntent.Photo);

    /// <summary>"2 blanke sider fjernet, 1 rettet opp", or null when nothing was done.</summary>
    private static string? PostProcessingSummary(ScanResult result)
    {
        var parts = new List<string>();
        if (result.BlankPagesRemoved > 0)
            parts.Add(result.BlankPagesRemoved == 1 ? "1 blank side fjernet" : $"{result.BlankPagesRemoved} blanke sider fjernet");
        if (result.PagesStraightened > 0)
            parts.Add(result.PagesStraightened == 1 ? "1 side rettet opp" : $"{result.PagesStraightened} sider rettet opp");
        return parts.Count == 0 ? null : string.Join(", ", parts) + ".";
    }

    // ── Preview and crop ───────────────────────────────────────────────────

    [ObservableProperty]
    public partial BitmapSource? PreviewImage { get; set; }

    [ObservableProperty]
    public partial ScanRegion PreviewArea { get; set; }

    /// <summary>Marked area on the preview, as fractions (0–1) of the image. Empty when nothing is marked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectionSizeText))]
    public partial Rect Selection { get; set; } = Rect.Empty;

    public bool HasSelection => !Selection.IsEmpty;

    /// <summary>Size of the marked area on paper, e.g. "Markert: 120 × 80 mm".</summary>
    public string SelectionSizeText => Selection.IsEmpty
        ? ""
        : $"Markert: {ToMillimeters(Selection.Width * PreviewArea.Width):0} × {ToMillimeters(Selection.Height * PreviewArea.Height):0} mm";

    private static double ToMillimeters(double units) => units / ScanRegion.UnitsPerInch * 25.4;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPage))]
    public partial bool ShowPreview { get; set; } = true;

    public bool ShowPage => !ShowPreview && SelectedPage is not null;

    // ── Document ───────────────────────────────────────────────────────────

    public ObservableCollection<PageViewModel> Pages { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPage))]
    [NotifyCanExecuteChangedFor(nameof(RotateLeftCommand), nameof(RotateRightCommand), nameof(DeletePageCommand), nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(StraightenPageCommand))]
    public partial PageViewModel? SelectedPage { get; set; }

    public string PagesHeader => Pages.Count switch
    {
        0 => "Ingen sider",
        1 => "1 side",
        var n => $"{n} sider"
    };

    public bool HasPages => Pages.Count > 0;

    // ── Busy state and messages ────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand),
        nameof(SavePdfCommand), nameof(ClearCommand), nameof(CancelCommand), nameof(RefreshScannersCommand), nameof(ConnectManualCommand), nameof(StraightenPageCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string BusyText { get; set; } = "";

    /// <summary>True when the busy state should cover the center view; false shows the small progress pill.</summary>
    [ObservableProperty]
    public partial bool IsBusyBlocking { get; set; }

    private string _busyLabel = "";

    public void Receive(ScanProgressMessage message)
    {
        if (!IsBusy || _cts?.IsCancellationRequested == true) return;
        var pages = message.PagesScanned == 1 ? "1 side" : $"{message.PagesScanned} sider";
        BusyText = $"{_busyLabel.TrimEnd(' ', '…')} – {pages} så langt …";
    }

    public void Receive(ExportProgressMessage message)
    {
        if (!IsBusy || _cts?.IsCancellationRequested == true) return;
        BusyText = $"Leser teksten – side {message.Page} av {message.PageCount} …";
    }

    [ObservableProperty]
    public partial bool IsInfoOpen { get; set; }

    [ObservableProperty]
    public partial string InfoTitle { get; set; } = "";

    [ObservableProperty]
    public partial string InfoMessage { get; set; } = "";

    [ObservableProperty]
    public partial InfoBarSeverity InfoSeverity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastSavedPdf))]
    public partial string? LastSavedPdf { get; set; }

    public bool HasLastSavedPdf => LastSavedPdf is not null && IsInfoOpen;

    partial void OnIsInfoOpenChanged(bool value) => OnPropertyChanged(nameof(HasLastSavedPdf));

    // ── Start-up and connection ────────────────────────────────────────────

    public async Task InitializeAsync()
    {
        await RefreshDocumentAsync();
        await LoadOcrLanguagesAsync();

        if (_settings.ScannerAddress is not null && ScannerAddress.TryParse(_settings.ScannerAddress, out var saved))
        {
            var known = new ScannerInfo(_settings.ScannerName ?? saved.Host, saved);
            Scanners.Add(known);
            SelectedScanner = known; // connects
        }

        await RefreshScannersAsync();
        _statusTimer.Start();
    }

    partial void OnSelectedScannerChanged(ScannerInfo? value)
    {
        if (value is not null) _ = ConnectAsync(value);
    }

    private async Task ConnectAsync(ScannerInfo scanner)
    {
        Capabilities = null;
        IsScannerReady = false;
        ScannerStatusText = "Kobler til …";
        try
        {
            var capabilities = await _mediator.Send(new GetScannerCapabilitiesQuery(scanner.BaseUri));
            if (SelectedScanner != scanner) return; // the user picked another one meanwhile

            Capabilities = capabilities;
            _settings.ScannerAddress = scanner.BaseUri.ToString();
            _settings.ScannerName = capabilities.MakeAndModel;
            UpdateSources();
            await RefreshStatusAsync();
        }
        catch (Exception ex) when (ex is DomainException or HttpRequestException or TaskCanceledException)
        {
            ScannerStatusText = "Får ikke kontakt";
            ShowWarning("Fant ikke skanneren", ex.Message);
        }
        catch (Exception ex)
        {
            // Started fire-and-forget from a property change, so nothing else would see this.
            ScannerStatusText = "Får ikke kontakt";
            ShowError(ex);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task RefreshScannersAsync()
    {
        IsSearching = true;
        try
        {
            var found = await _mediator.Send(new DiscoverScannersQuery(TimeSpan.FromSeconds(5)));
            foreach (var scanner in found.Where(f => Scanners.All(s => s.BaseUri != f.BaseUri)))
                Scanners.Add(scanner);

            if (SelectedScanner is null && Scanners.Count > 0) SelectedScanner = Scanners[0];
            if (Scanners.Count == 0)
                ShowWarning("Fant ingen skannere", "Sjekk at skriveren er på samme nettverk, eller skriv inn IP-adressen under «Legg til med adresse».");
        }
        finally
        {
            IsSearching = false;
        }
    }

    private bool CanSearch() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private void ConnectManual()
    {
        if (!ScannerAddress.TryParse(ManualAddress, out var uri))
        {
            ShowWarning("Ugyldig adresse", "Skriv inn IP-adressen eller navnet til skriveren, for eksempel 192.168.1.119.");
            return;
        }

        var scanner = Scanners.FirstOrDefault(s => s.BaseUri == uri) ?? new ScannerInfo(uri.Host, uri);
        if (!Scanners.Contains(scanner)) Scanners.Add(scanner);
        SelectedScanner = scanner;
        ManualAddress = "";
    }

    private async Task RefreshStatusAsync()
    {
        if (SelectedScanner is not { } scanner || IsBusy) return;
        try
        {
            var status = await _mediator.Send(new GetScannerStatusQuery(scanner.BaseUri));
            IsScannerReady = status.State == ScannerState.Idle;
            var state = status.State switch
            {
                ScannerState.Idle => "Klar",
                ScannerState.Processing => "Opptatt",
                ScannerState.Stopped or ScannerState.Down => "Ikke klar",
                _ => "Ukjent status"
            };
            var feeder = Capabilities?.Feeder is null || status.FeederState is null
                ? ""
                : status.FeederLoaded ? " · papir i materen" : " · materen er tom";
            ScannerStatusText = state + feeder;
        }
        catch (Exception ex) when (ex is DomainException or HttpRequestException or TaskCanceledException)
        {
            IsScannerReady = false;
            ScannerStatusText = "Får ikke kontakt";
        }
    }

    // ── Options ────────────────────────────────────────────────────────────

    private void UpdateSources()
    {
        _isUpdatingOptions = true;
        try
        {
            Sources.Clear();
            if (Capabilities?.Platen is not null) Sources.Add(new("Glassplate", ScanSource.Platen));
            if (Capabilities?.Feeder is not null) Sources.Add(new("Dokumentmater", ScanSource.Feeder));
            SelectedSource = Sources.FirstOrDefault(s => s.Value == _settings.Source) ?? Sources.FirstOrDefault();
        }
        finally
        {
            _isUpdatingOptions = false;
        }
        UpdateOptionsForSource();
        SelectedIntent = Intents.FirstOrDefault(i => i.Value == _settings.Intent) ?? Intents[0];
    }

    partial void OnSelectedSourceChanged(Option<ScanSource>? value)
    {
        if (value is not null) _settings.Source = value.Value;
        if (!_isUpdatingOptions) UpdateOptionsForSource();
    }

    private void UpdateOptionsForSource()
    {
        if (Capabilities is null || SelectedSource is null) return;
        var input = Capabilities.For(SelectedSource.Value);
        if (input is null) return;

        _isUpdatingOptions = true;
        try
        {
            Resolutions.Clear();
            foreach (var dpi in input.Resolutions) Resolutions.Add(new($"{dpi} dpi", dpi));
            SelectedResolution = Resolutions.FirstOrDefault(r => r.Value == _settings.Resolution)
                                 ?? Resolutions.OrderBy(r => Math.Abs(r.Value - 300)).FirstOrDefault();

            ColorModes.Clear();
            foreach (var mode in input.ColorModes)
                ColorModes.Add(new(mode == ColorMode.Color ? "Farge" : "Gråtoner", mode));
            SelectedColorMode = ColorModes.FirstOrDefault(c => c.Value == _settings.ColorMode) ?? ColorModes.FirstOrDefault();

            Sizes.Clear();
            if (SelectedSource.Value == ScanSource.Platen)
            {
                if (HasSelection) Sizes.Add(new("Markert område", SizeOption.SelectionKey, null));
                Sizes.Add(new("Hele glassplaten", SizeOption.FullKey, input.FullArea));
            }
            foreach (var paper in PaperSize.All.Where(p => p.FitsIn(input)))
                Sizes.Add(new(paper.Name, paper.Name, paper.ToRegion()));

            SelectedSize = (HasSelection && IsPlaten ? Sizes.FirstOrDefault(s => s.IsSelection) : null)
                           ?? Sizes.FirstOrDefault(s => s.Key == _settings.PaperSize)
                           ?? Sizes.FirstOrDefault(s => s.Key == "A4")
                           ?? Sizes.FirstOrDefault();
        }
        finally
        {
            _isUpdatingOptions = false;
        }
    }

    partial void OnSelectedResolutionChanged(Option<int>? value)
    {
        if (value is not null && !_isUpdatingOptions) _settings.Resolution = value.Value;
    }

    partial void OnSelectedColorModeChanged(Option<ColorMode>? value)
    {
        if (value is not null && !_isUpdatingOptions) _settings.ColorMode = value.Value;
    }

    partial void OnSelectedIntentChanged(Option<ScanIntent>? value)
    {
        if (value is not null) _settings.Intent = value.Value;
    }

    partial void OnSelectedSizeChanged(SizeOption? value)
    {
        if (value is not null && !value.IsSelection && !_isUpdatingOptions) _settings.PaperSize = value.Key;
    }

    partial void OnIsDuplexChanged(bool value) => _settings.Duplex = value;

    partial void OnRotateBacks180Changed(bool value) => _settings.RotateBacks180 = value;

    partial void OnSelectionChanged(Rect value)
    {
        if (!IsPlaten) return;
        var current = Sizes.FirstOrDefault(s => s.IsSelection);
        if (value.IsEmpty)
        {
            if (current is null) return;
            var wasSelected = SelectedSize == current;
            Sizes.Remove(current);
            if (wasSelected)
                SelectedSize = Sizes.FirstOrDefault(s => s.Key == _settings.PaperSize) ?? Sizes.FirstOrDefault();
        }
        else
        {
            if (current is null)
            {
                current = new SizeOption("Markert område", SizeOption.SelectionKey, null);
                Sizes.Insert(0, current);
            }
            SelectedSize = current;
        }
    }

    private ScanSettings BuildSettings()
    {
        var input = Capabilities?.For(SelectedSource!.Value) ?? throw new DomainException("Velg en skanner først.");
        var region = SelectedSize switch
        {
            { IsSelection: true } when !Selection.IsEmpty => new ScanRegion(
                PreviewArea.X + (int)Math.Round(Selection.X * PreviewArea.Width),
                PreviewArea.Y + (int)Math.Round(Selection.Y * PreviewArea.Height),
                (int)Math.Round(Selection.Width * PreviewArea.Width),
                (int)Math.Round(Selection.Height * PreviewArea.Height)),
            { Region: { } r } => r,
            _ => PaperSize.A4.ToRegion()
        };

        return new ScanSettings(
            SelectedSource!.Value,
            SelectedColorMode?.Value ?? ColorMode.Color,
            SelectedResolution?.Value ?? 300,
            SelectedIntent?.Value ?? ScanIntent.Document,
            region.ClampTo(input.MaxWidth, input.MaxHeight));
    }

    // ── Scanning ───────────────────────────────────────────────────────────

    private bool CanScanAtAll() => !IsBusy && Capabilities is not null && SelectedSource is not null;

    private bool CanPreview() => CanScanAtAll() && Capabilities?.Platen is not null;

    private bool CanScanSingle() => CanScanAtAll() && !(IsFeeder && IsDuplex);

    private bool CanScanFronts() => CanScanAtAll() && IsFeeder && IsDuplex;

    private bool CanScanBacks() => CanScanFronts() && IsAwaitingBacks;

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private Task PreviewAsync() => RunAsync("Lager forhåndsvisning …", async ct =>
    {
        var result = await _mediator.Send(new ScanPreviewCommand(SelectedScanner!.BaseUri), ct);
        PreviewImage = ToBitmap(result.Image);
        PreviewArea = result.Area;
        Selection = Rect.Empty;
        if (!IsPlaten) SelectedSource = Sources.FirstOrDefault(s => s.Value == ScanSource.Platen);
        ShowPreview = true;
    });

    [RelayCommand(CanExecute = nameof(CanScanSingle))]
    private Task ScanAsync() => RunAsync(IsFeeder ? "Skanner fra dokumentmateren …" : "Skanner …", async ct =>
    {
        var result = await _mediator.Send(new ScanPagesCommand(SelectedScanner!.BaseUri, BuildSettings(), CurrentScanOptions()), ct);
        _hasUnsavedPages = true;
        CloseInfo();
        var summary = PostProcessingSummary(result);
        if (result.PagesScanned > 1 || summary is not null)
            ShowSuccess("Ferdig", $"{(result.PagesScanned == 1 ? "1 side" : $"{result.PagesScanned} sider")} skannet. {summary}".Trim());
    }, blocking: false);

    [RelayCommand(CanExecute = nameof(CanScanFronts))]
    private Task ScanFrontsAsync() => RunAsync("Skanner forsidene …", async ct =>
    {
        var result = await _mediator.Send(new ScanDuplexFrontsCommand(SelectedScanner!.BaseUri, BuildSettings(), CurrentScanOptions()), ct);
        _hasUnsavedPages = true;
        ShowInfo("Snu bunken",
            $"{result.PagesScanned} forsider er skannet. Ta bunken ut, snu den over langsiden uten å endre rekkefølgen, " +
            "legg den i materen igjen og trykk «2. Skann baksider».");
    }, blocking: false);

    [RelayCommand(CanExecute = nameof(CanScanBacks))]
    private Task ScanBacksAsync() => RunAsync("Skanner baksidene …", async ct =>
    {
        var result = await _mediator.Send(new ScanDuplexBacksCommand(SelectedScanner!.BaseUri, BuildSettings(), RotateBacks180, CurrentScanOptions()), ct);
        var summary = PostProcessingSummary(result);
        if (result.Warning is not null) ShowWarning("Sjekk rekkefølgen", $"{result.Warning} {summary}".Trim());
        else ShowSuccess("Tosidig skanning ferdig", $"{result.PagesScanned} baksider er flettet inn. {summary}".Trim());
    }, blocking: false);

    [RelayCommand(CanExecute = nameof(IsAwaitingBacks))]
    private async Task CancelDuplexAsync()
    {
        await _mediator.Send(new CancelDuplexCommand());
        CloseInfo();
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel()
    {
        if (_cts is null || _cts.IsCancellationRequested) return;
        BusyText = "Avbryter …";
        _cts.Cancel();
    }

    // ── Pages ──────────────────────────────────────────────────────────────

    private bool HasSelectedPage() => SelectedPage is not null;

    [RelayCommand(CanExecute = nameof(HasSelectedPage))]
    private Task RotateLeftAsync() => _mediator.Send(new RotatePageCommand(SelectedPage!.Id, -90));

    [RelayCommand(CanExecute = nameof(HasSelectedPage))]
    private Task RotateRightAsync() => _mediator.Send(new RotatePageCommand(SelectedPage!.Id, 90));

    [RelayCommand(CanExecute = nameof(CanStraighten))]
    private Task StraightenPageAsync() => RunAsync("Retter opp siden …", async ct =>
    {
        var result = await _mediator.Send(new StraightenPageCommand(SelectedPage!.Id), ct);
        if (result.Degrees == 0) ShowInfo("Siden er rett", "Fant ingen skjevhet å rette opp.");
        else ShowSuccess("Rettet opp", $"Siden er dreid {Math.Abs(result.Degrees):0.0}°.");
    }, blocking: false);

    private bool CanStraighten() => HasSelectedPage() && !IsBusy;

    [RelayCommand]
    private Task RotateAllAsync() => _mediator.Send(new RotateAllPagesCommand(90));

    [RelayCommand(CanExecute = nameof(HasSelectedPage))]
    private async Task DeletePageAsync()
    {
        var page = SelectedPage!;
        var index = Pages.IndexOf(page);
        await _mediator.Send(new DeletePageCommand(page.Id));
        SelectedPage = Pages.Count == 0 ? null : Pages[Math.Min(index, Pages.Count - 1)];
    }

    [RelayCommand(CanExecute = nameof(HasSelectedPage))]
    private Task MoveUpAsync() => MoveSelected(-1);

    [RelayCommand(CanExecute = nameof(HasSelectedPage))]
    private Task MoveDownAsync() => MoveSelected(+1);

    private Task MoveSelected(int delta)
    {
        var page = SelectedPage!;
        var target = Pages.IndexOf(page) + delta;
        return target < 0 || target >= Pages.Count
            ? Task.CompletedTask
            : _mediator.Send(new MovePageCommand(page.Id, target));
    }

    /// <summary>Called by drag and drop in the page list.</summary>
    public Task MovePageAsync(PageViewModel page, int targetIndex) =>
        _mediator.Send(new MovePageCommand(page.Id, targetIndex));

    private bool CanUseDocument() => !IsBusy && Pages.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private async Task ClearAsync()
    {
        if (_hasUnsavedPages &&
            !await _dialogs.ConfirmAsync("Nytt dokument", $"Dokumentet har {PagesHeader} som ikke er lagret. Vil du forkaste dem?", "Forkast"))
            return;

        await _mediator.Send(new ClearDocumentCommand());
        _hasUnsavedPages = false;
        ShowPreview = true;
        CloseInfo();
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private async Task SavePdfAsync()
    {
        var path = _dialogs.AskSavePdfPath(_settings.SaveFolder, $"Skann {DateTime.Now:yyyy-MM-dd HHmm}.pdf");
        if (path is null) return;

        var language = SearchablePdf ? SelectedOcrLanguage?.Tag : null;
        await RunAsync(language is null ? "Lagrer PDF …" : "Leser teksten …", async ct =>
        {
            var result = await _mediator.Send(new ExportPdfCommand(path, language), ct);
            _settings.SaveFolder = Path.GetDirectoryName(path);
            _hasUnsavedPages = false;
            var searchable = language is null ? "" : result.WordsRecognized > 0 ? ", søkbar" : ", fant ingen tekst";
            ShowSuccess("PDF lagret", $"{Path.GetFileName(result.Path)} ({result.PageCount} {(result.PageCount == 1 ? "side" : "sider")}{searchable})");
            LastSavedPdf = result.Path;
        });
    }

    [RelayCommand]
    private void OpenLastPdf()
    {
        if (LastSavedPdf is not null && File.Exists(LastSavedPdf)) _dialogs.Open(LastSavedPdf);
    }

    [RelayCommand]
    private void ShowLastPdfInFolder()
    {
        if (LastSavedPdf is not null && File.Exists(LastSavedPdf)) _dialogs.ShowInFolder(LastSavedPdf);
    }

    [RelayCommand]
    private void BackToPreview()
    {
        ShowPreview = true;
    }

    [RelayCommand]
    private void ClearSelection() => Selection = Rect.Empty;

    partial void OnSelectedPageChanged(PageViewModel? value)
    {
        if (value is not null) ShowPreview = false;
    }

    public void Receive(DocumentChangedMessage message) => _ = RefreshDocumentAsync();

    private async Task RefreshDocumentAsync()
    {
        var document = await _mediator.Send(new GetDocumentQuery());
        var existing = Pages.ToDictionary(p => p.Id);
        PageViewModel? added = null;

        for (var i = 0; i < document.Pages.Count; i++)
        {
            var dto = document.Pages[i];
            if (existing.TryGetValue(dto.Id, out var vm) && vm.ImagePath != dto.ImagePath)
            {
                // The image was replaced (straightened): a fresh view model loads the new one.
                var wasSelected = SelectedPage == vm;
                var replacement = new PageViewModel(dto.Id, dto.ImagePath);
                Pages[Pages.IndexOf(vm)] = replacement;
                vm = replacement;
                if (wasSelected) SelectedPage = vm;
            }
            if (vm is null)
            {
                vm = new PageViewModel(dto.Id, dto.ImagePath);
                added = vm;
            }
            vm.Number = dto.Number;
            vm.Rotation = dto.Rotation;

            var current = Pages.IndexOf(vm);
            if (current == i) continue;
            if (current >= 0) Pages.Move(current, i);
            else Pages.Insert(i, vm);
        }
        while (Pages.Count > document.Pages.Count) Pages.RemoveAt(Pages.Count - 1);

        // Follow the scan: show each new page as it arrives.
        if (added is not null) SelectedPage = added;
        if (SelectedPage is not null && !Pages.Contains(SelectedPage)) SelectedPage = null;

        IsAwaitingBacks = document.IsAwaitingDuplexBacks;
        PendingFronts = document.PendingDuplexFronts;
        if (Pages.Count == 0) _hasUnsavedPages = false;
        OnPropertyChanged(nameof(PagesHeader));
        OnPropertyChanged(nameof(HasPages));
        OnPropertyChanged(nameof(ShowPage));
        SavePdfCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    public bool HasUnsavedPages => _hasUnsavedPages && Pages.Count > 0;

    public WindowPlacement? WindowPlacement
    {
        get => _settings.Window;
        set => _settings.Window = value;
    }

    public void SaveSettings() => _settingsStore.Save(_settings);

    /// <param name="blocking">
    /// True covers the center view (preview, saving). False shows a small progress pill instead,
    /// so the pages can be watched as they arrive.
    /// </param>
    private async Task RunAsync(string busyText, Func<CancellationToken, Task> action, bool blocking = true)
    {
        if (IsBusy) return;
        _cts = new CancellationTokenSource();
        _busyLabel = busyText;
        BusyText = busyText;
        IsBusyBlocking = blocking;
        IsBusy = true;
        try
        {
            await action(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            ShowInfo("Avbrutt", "Skanningen ble avbrutt.");
        }
        catch (DomainException ex)
        {
            ShowWarning("Det gikk ikke", ex.Message);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            IsBusy = false;
            IsBusyBlocking = false;
            _cts.Dispose();
            _cts = null;
            await RefreshStatusAsync();
        }
    }

    public void ShowError(Exception ex)
    {
        _logger.LogError(ex, "Feil i brukergrensesnittet");
        ShowMessage("Noe gikk galt", ex.Message, InfoBarSeverity.Error);
    }

    private void ShowWarning(string title, string message) => ShowMessage(title, message, InfoBarSeverity.Warning);

    private void ShowInfo(string title, string message) => ShowMessage(title, message, InfoBarSeverity.Informational);

    private void ShowSuccess(string title, string message) => ShowMessage(title, message, InfoBarSeverity.Success);

    private void ShowMessage(string title, string message, InfoBarSeverity severity)
    {
        LastSavedPdf = null;
        InfoTitle = title;
        InfoMessage = message;
        InfoSeverity = severity;
        IsInfoOpen = true;
    }

    private void CloseInfo() => IsInfoOpen = false;

    private static BitmapImage ToBitmap(byte[] jpeg)
    {
        using var stream = new MemoryStream(jpeg);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
