using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Services;
using ScanTalon.Application.Abstractions;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Domain;
using ScanTalon.Infrastructure.Escl;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

/// <summary>A profile in the "Profiles on the panel" menu: whether it gets an entry of its own on the scanner's panel.</summary>
/// <param name="key">The profile's key (see <see cref="MainViewModel.ProfileKey"/>).</param>
/// <param name="text">The profile's name as shown.</param>
/// <param name="isOn">Whether it is on the panel now.</param>
/// <param name="changed">Called when the user ticks or unticks it.</param>
public sealed partial class PanelProfileChoice(string key, string text, bool isOn, Action<PanelProfileChoice> changed) : ObservableObject
{
    /// <summary>The profile's key.</summary>
    public string Key { get; } = key;

    /// <summary>The profile's name.</summary>
    public string Text { get; } = text;

    /// <summary>Whether the profile has an entry on the panel.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; set; } = isOn;

    partial void OnIsOnChanged(bool value) => changed(this);
}

// Starting a scan at the scanner: ScanTalon appears on the scanner's panel under "Scan to computer",
// and picking it there runs "Scan to folder" here; chosen profiles get entries of their own.
public sealed partial class MainViewModel
{
    /// <summary>ScanTalon on the panel of the chosen scanner, or null when it is not offered there.</summary>
    private IAsyncDisposable? _panelOffer;

    /// <summary>Serialises offering and withdrawing, which are started by changes that may come quickly after each other.</summary>
    private readonly SemaphoreSlim _panelGate = new(1, 1);

    /// <summary>Offer ScanTalon on the scanner's own panel ("Scan to computer").</summary>
    [ObservableProperty]
    public partial bool UseScannerButton { get; set; }

    /// <summary>The profiles, each with whether it has its own entry on the panel (the Scan menu lists them).</summary>
    public ObservableCollection<PanelProfileChoice> PanelProfileChoices { get; } = [];

    /// <summary>How a profile is remembered: a built-in one by its text key, so it survives a change of language.</summary>
    internal static string ProfileKey(ScanProfile profile) => profile.NameKey ?? profile.Name;

    /// <summary>
    /// A name on the panel, with the computer and the user, so several computers (and users) are told
    /// apart. Plain ASCII punctuation: scanner screens do not all have every character.
    /// </summary>
    private static string PanelName(string? profile)
    {
        var name = profile is null
            ? $"ScanTalon {Environment.MachineName} ({Environment.UserName})"
            : $"{profile} - {Environment.MachineName} ({Environment.UserName})";
        return name.Length <= 48 ? name : name[..48];
    }

    /// <summary>The entries: the plain one with the settings chosen in the app, then one per chosen profile.</summary>
    private List<PanelDestination> PanelDestinations() =>
    [
        new("", PanelName(null)),
        .. PanelProfileChoices.Where(c => c.IsOn).Select(c => new PanelDestination(c.Key, PanelName(c.Text)))
    ];

    /// <summary>Fills the menu from the profiles; called whenever the list of profiles is rebuilt.</summary>
    private void RebuildPanelChoices()
    {
        PanelProfileChoices.Clear();
        foreach (var option in Profiles.Where(p => p.Value is not null))
        {
            var key = ProfileKey(option.Value!);
            PanelProfileChoices.Add(new PanelProfileChoice(key, option.Text, _settings.PanelProfiles.Contains(key), OnPanelProfileChanged));
        }
        // A deleted profile leaves the panel too.
        if (_settings.PanelProfiles.RemoveAll(k => PanelProfileChoices.All(c => c.Key != k)) > 0) _ = UpdatePanelOfferAsync();
    }

    private void OnPanelProfileChanged(PanelProfileChoice choice)
    {
        _settings.PanelProfiles.Remove(choice.Key);
        if (choice.IsOn) _settings.PanelProfiles.Add(choice.Key);
        _ = UpdatePanelOfferAsync();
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
                _panelOffer = await _scannerPanel.OfferAsync(scanner.BaseUri.Host, PanelDestinations(), OnPanelPressedAsync, CancellationToken.None);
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
    /// The user picked one of this computer's entries on the scanner's panel (on a background thread):
    /// scan to the folder as with Ctrl+Alt+S, after a moment for the scanner to finish showing its own
    /// screen. A profile's entry scans with that profile, and the choices in the app are put back after.
    /// </summary>
    /// <param name="key">The entry's key: empty for the plain entry, else a profile's key.</param>
    private Task OnPanelPressedAsync(string key) => System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        var profile = Profiles.Select(p => p.Value).FirstOrDefault(p => p is not null && ProfileKey(p) == key);
        await ScanToFolderWithProfileAsync(profile, Application.Documents.Actions.SaveSource.Panel);
    }).Task.Unwrap();

    /// <summary>
    /// Scans to the folder as with Ctrl+Alt+S; with <paramref name="profile"/>, with that profile's
    /// settings, and the choices in the app are put back after. Used by the scanner's panel, the command
    /// line and the local API.
    /// </summary>
    private Task ScanToFolderWithProfileAsync(ScanProfile? profile, Application.Documents.Actions.SaveSource source) =>
        profile is null || IsBusy
            ? ScanToFolderFromShortcutAsync(source)
            : WithProfileAsync(profile, () => ScanToFolderFromShortcutAsync(source));

    /// <summary>
    /// Runs <paramref name="work"/> with <paramref name="profile"/>'s settings, selected so the file name's
    /// {profile} and the actions' profile condition see it, and puts the choices in the app back after.
    /// </summary>
    private async Task WithProfileAsync(ScanProfile profile, Func<Task> work)
    {
        var before = CurrentAsProfile("");
        var selectedBefore = SelectedProfile;
        Apply(profile);
        // Selected too, without applying it again.
        _applyingProfile = true;
        try
        {
            SelectedProfile = Profiles.FirstOrDefault(p => p.Value == profile) ?? SelectedProfile;
        }
        finally
        {
            _applyingProfile = false;
        }
        try
        {
            await work();
        }
        finally
        {
            Apply(before);
            SelectMatchingProfile();
            if (selectedBefore?.Value is not null && SelectedProfile != selectedBefore && Profiles.Contains(selectedBefore)) SelectedProfile = selectedBefore;
        }
    }
}
