using System.Collections.ObjectModel;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Scanning.Queries;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Finding scanners on the network, connecting to one, and keeping its status up to date.
public sealed partial class MainViewModel
{
    /// <summary>How the status line is produced; re-evaluated on a language change.</summary>
    private Func<string> _scannerStatus = () => Strings.Status_NotConnected;

    /// <summary>Scanners found on the network or added by address.</summary>
    public ObservableCollection<ScannerInfo> Scanners { get; } = [];

    /// <summary>The scanner in use. Choosing one connects to it.</summary>
    [ObservableProperty]
    public partial ScannerInfo? SelectedScanner { get; set; }

    /// <summary>What the user typed under "Add by address".</summary>
    [ObservableProperty]
    public partial string ManualAddress { get; set; } = "";

    /// <summary>What the connected scanner can do; null until connected. The scan options are built from it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDuplexFeeder), nameof(IsDuplexMode), nameof(IsOnePassDuplex), nameof(DuplexToggleText), nameof(SettingsSummary))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand), nameof(ScanToFolderCommand))]
    public partial ScannerCapabilities? Capabilities { get; set; }

    /// <summary>One line about the scanner, e.g. "Ready · paper in the feeder".</summary>
    public string ScannerStatusText => _scannerStatus();

    /// <summary>True when the scanner reports idle; colors the status dot green.</summary>
    [ObservableProperty]
    public partial bool IsScannerReady { get; set; }

    /// <summary>True while the network is being searched; shows a small spinner.</summary>
    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    private void SetScannerStatus(Func<string> text)
    {
        _scannerStatus = text;
        OnPropertyChanged(nameof(ScannerStatusText));
    }

    partial void OnSelectedScannerChanged(ScannerInfo? value)
    {
        // Fire and forget: ConnectAsync reports its own failures.
        if (value is not null) _ = ConnectAsync(value);
        _ = UpdatePanelOfferAsync();
    }

    /// <summary>Reads the capabilities of <paramref name="scanner"/>, remembers it and builds the options.</summary>
    private async Task ConnectAsync(ScannerInfo scanner)
    {
        Capabilities = null;
        IsScannerReady = false;
        SetScannerStatus(() => Strings.Status_Connecting);
        try
        {
            var capabilities = await _mediator.Send(new GetScannerCapabilitiesQuery(scanner.BaseUri));
            if (SelectedScanner != scanner) return; // the user picked another one meanwhile

            Capabilities = capabilities;
            _settings.ScannerAddress = scanner.BaseUri.ToString();
            if (!string.IsNullOrWhiteSpace(capabilities.MakeAndModel)) _settings.ScannerName = capabilities.MakeAndModel;
            UpdateSources();
            await RefreshStatusAsync();
        }
        catch (DomainException ex)
        {
            SetScannerStatus(() => Strings.Status_Unreachable);
            ShowWarning(() => Strings.Msg_ScannerNotFound_Title, () => Text.Error(ex));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            SetScannerStatus(() => Strings.Status_Unreachable);
            ShowWarning(() => Strings.Msg_ScannerNotFound_Title, () => ex.Message);
        }
        catch (Exception ex)
        {
            // Started fire-and-forget from a property change, so nothing else would see this.
            SetScannerStatus(() => Strings.Status_Unreachable);
            ShowError(ex);
        }
    }

    /// <summary>Searches the network (mDNS) and adds scanners not already in the list.</summary>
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
            if (Scanners.Count == 0) ShowWarning(() => Strings.Msg_NoScanners_Title, () => Strings.Msg_NoScanners);
        }
        finally
        {
            IsSearching = false;
        }
    }

    private bool CanSearch() => !IsBusy;

    /// <summary>
    /// Connects to the address the user typed (an IP address, a host name or a full eSCL URL). An
    /// address without a scheme is tried over HTTP first and then over HTTPS, since some scanners
    /// speak eSCL over HTTPS only.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task ConnectManualAsync()
    {
        var typed = ManualAddress;
        if (!ScannerAddress.TryParse(typed, out var uri))
        {
            ShowWarning(() => Strings.Msg_InvalidAddress_Title, () => Strings.Msg_InvalidAddress);
            return;
        }

        ManualAddress = "";
        if (!typed.Contains("://", StringComparison.Ordinal))
        {
            SetScannerStatus(() => Strings.Status_Connecting);
            var chosenBefore = SelectedScanner;
            var reachable = await ReachableAddressAsync(uri);
            if (reachable is null)
            {
                var host = uri.Host;
                SetScannerStatus(() => Strings.Status_Unreachable);
                ShowWarning(() => Strings.Msg_Failed_Title, () => Text.Format(Strings.Msg_ScannerNotFound, host));
                return;
            }
            uri = reachable;
            // The user picked another scanner in the list while the address was being tried: respect that.
            if (SelectedScanner != chosenBefore)
            {
                if (Scanners.All(s => s.BaseUri != uri)) Scanners.Add(new ScannerInfo(uri.Host, uri));
                return;
            }
        }

        var scanner = Scanners.FirstOrDefault(s => s.BaseUri == uri) ?? new ScannerInfo(uri.Host, uri);
        if (!Scanners.Contains(scanner)) Scanners.Add(scanner);
        SelectedScanner = scanner;
    }

    /// <summary>How long each probe of a typed address may take: a scanner on the local network answers within a second or two.</summary>
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// <paramref name="http"/> when the scanner answers there, else its HTTPS address when that answers;
    /// null when neither does.
    /// </summary>
    /// <remarks>
    /// Each attempt is limited to <see cref="ProbeTimeout"/>: without a limit, an address with nothing behind
    /// it would wait for the network timeout twice. The capabilities read here are cached by the client,
    /// so connecting afterwards costs nothing.
    /// </remarks>
    private async Task<Uri?> ReachableAddressAsync(Uri http)
    {
        foreach (var candidate in new[] { http, ScannerAddress.WithHttps(http) })
        {
            using var timeout = new CancellationTokenSource(ProbeTimeout);
            try
            {
                await _mediator.Send(new GetScannerCapabilitiesQuery(candidate), timeout.Token);
                return candidate;
            }
            // Any failure counts, also a web page instead of eSCL (port 80 serving the printer's site)
            // and the timeout (an OperationCanceledException from our own token).
            catch (Exception ex)
            {
                _logger.LogInformation("No eSCL scanner at {Address}: {Message}", candidate, ex.Message);
            }
        }
        return null;
    }

    /// <summary>True while a timer-driven status request is still waiting for an answer.</summary>
    private bool _polling;

    /// <summary>
    /// The timer's status refresh. Skipped while the previous one is still waiting: an unreachable
    /// scanner takes longer than the timer interval to time out, and requests would otherwise pile up.
    /// </summary>
    private async Task PollStatusAsync()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            await RefreshStatusAsync();
        }
        finally
        {
            _polling = false;
        }
    }

    /// <summary>
    /// Asks the scanner how it is doing. Skipped while busy: the scan itself is talking to the scanner,
    /// and some scanners answer slowly to several clients at once.
    /// </summary>
    private async Task RefreshStatusAsync()
    {
        if (SelectedScanner is not { } scanner || IsBusy) return;
        try
        {
            var status = await _mediator.Send(new GetScannerStatusQuery(scanner.BaseUri));
            IsScannerReady = status.State == ScannerState.Idle;
            var hasFeeder = Capabilities?.Feeder is not null && status.FeederState is not null;
            SetScannerStatus(() => StatusText(status, hasFeeder));
        }
        catch (Exception ex) when (ex is DomainException or HttpRequestException or OperationCanceledException)
        {
            IsScannerReady = false;
            SetScannerStatus(() => Strings.Status_Unreachable);
        }
    }

    /// <summary>"Ready", or "Ready · paper in the feeder" for scanners that report the feeder.</summary>
    private static string StatusText(ScannerStatus status, bool hasFeeder)
    {
        var state = status.State switch
        {
            ScannerState.Idle => Strings.Status_Ready,
            ScannerState.Processing => Strings.Status_Busy,
            ScannerState.Stopped or ScannerState.Down => Strings.Status_NotReady,
            _ => Strings.Status_Unknown
        };
        if (!hasFeeder) return state;
        var feeder = status.FeederLoaded ? Strings.Status_FeederLoaded : Strings.Status_FeederEmpty;
        return Text.Format(Strings.Status_WithFeeder, state, feeder);
    }
}
