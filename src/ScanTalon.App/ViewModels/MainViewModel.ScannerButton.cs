using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Domain;
using ScanTalon.Infrastructure.Escl;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Starting a scan at the scanner: ScanTalon appears on the scanner's panel under "Scan to computer",
// and picking it there runs "Scan to folder" here.
public sealed partial class MainViewModel
{
    /// <summary>ScanTalon on the panel of the chosen scanner, or null when it is not offered there.</summary>
    private IAsyncDisposable? _panelOffer;

    /// <summary>Serialises offering and withdrawing, which are started by changes that may come quickly after each other.</summary>
    private readonly SemaphoreSlim _panelGate = new(1, 1);

    /// <summary>Offer ScanTalon on the scanner's own panel ("Scan to computer").</summary>
    [ObservableProperty]
    public partial bool UseScannerButton { get; set; }

    /// <summary>The name on the panel: the program, the computer and the user, so several computers (and users) are told apart.</summary>
    private static string PanelName
    {
        get
        {
            var name = $"ScanTalon {Environment.MachineName} ({Environment.UserName})";
            return name.Length <= 48 ? name : name[..48];
        }
    }

    partial void OnUseScannerButtonChanged(bool value)
    {
        _settings.ScannerButton = value;
        _ = UpdatePanelOfferAsync();
    }

    /// <summary>
    /// Puts ScanTalon on the panel of the chosen network scanner, or takes it off: called when the option
    /// or the scanner changes. A scanner without "Scan to computer" gets a message and the option stays,
    /// for the next scanner.
    /// </summary>
    private async Task UpdatePanelOfferAsync()
    {
        await _panelGate.WaitAsync();
        try
        {
            await WithdrawPanelOfferCoreAsync();
            // Only network scanners have a panel ScanTalon can reach; a USB scanner's button belongs to its driver.
            if (!UseScannerButton || SelectedScanner is not { } scanner || !ScannerAddress.TryParse(scanner.BaseUri.ToString(), out _)) return;
            try
            {
                _panelOffer = await _scannerPanel.OfferAsync(scanner.BaseUri.Host, PanelName, OnPanelPressedAsync, CancellationToken.None);
            }
            catch (DomainException ex)
            {
                ShowWarning(() => Strings.Msg_ScannerButton_Title, () => Text.Error(ex));
            }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Could not listen for the scanner's events");
                ShowWarning(() => Strings.Msg_ScannerButton_Title, () => Strings.Msg_ScannerButton_NoListen);
            }
        }
        finally
        {
            _panelGate.Release();
        }
    }

    /// <summary>Takes ScanTalon off the scanner's panel; called when the window closes.</summary>
    public async Task WithdrawPanelOfferAsync()
    {
        await _panelGate.WaitAsync();
        try
        {
            await WithdrawPanelOfferCoreAsync();
        }
        finally
        {
            _panelGate.Release();
        }
    }

    private async Task WithdrawPanelOfferCoreAsync()
    {
        if (_panelOffer is not { } offer) return;
        _panelOffer = null;
        await offer.DisposeAsync();
    }

    /// <summary>
    /// The user picked this computer on the scanner's panel (on a background thread): scan to the folder
    /// as with Ctrl+Alt+S, after a moment for the scanner to finish showing its own screen.
    /// </summary>
    private Task OnPanelPressedAsync() => System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        await ScanToFolderFromShortcutAsync();
    }).Task.Unwrap();
}
