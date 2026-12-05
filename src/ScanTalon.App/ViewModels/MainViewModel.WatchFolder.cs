using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Inbox;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Scans that arrive in a folder: the scanner's own "Scan to network folder" writes a file into a folder
// shared from this computer, and ScanTalon brings it in, names it and saves it like "Scan to folder".
// This starts a scan at the scanner also where its "Scan to computer" only serves the maker's software.
public sealed partial class MainViewModel
{
    /// <summary>The running watch, or null when the folder is not watched.</summary>
    private IDisposable? _inboxWatch;

    /// <summary>Said once per watch that a file waits for a save folder, so a stack of files does not repeat it.</summary>
    private bool _toldNoSaveFolder;

    /// <summary>Bring in the scans that arrive in <see cref="WatchFolder"/>.</summary>
    [ObservableProperty]
    public partial bool UseWatchFolder { get; set; }

    /// <summary>The folder the scanner saves into, shared on the network; null until chosen.</summary>
    [ObservableProperty]
    public partial string? WatchFolder { get; set; }

    partial void OnUseWatchFolderChanged(bool value)
    {
        _settings.UseWatchFolder = value;
        RestartWatching(askIfMissing: value);
    }

    partial void OnWatchFolderChanged(string? value) => _settings.WatchFolder = value;

    /// <summary>Scan → Choose the watched folder: picks the folder and starts watching it.</summary>
    [RelayCommand]
    private void ChooseWatchFolder()
    {
        if (_dialogs.AskFolder(WatchFolder) is not { } chosen) return;
        WatchFolder = chosen;
        if (UseWatchFolder) RestartWatching(askIfMissing: false);
        else UseWatchFolder = true; // starts watching
    }

    /// <summary>Starts the watch remembered from last time; called once start-up is done.</summary>
    private void StartWatchingAtStart()
    {
        WatchFolder = _settings.WatchFolder;
        // Set without the change handler's question: a folder that is gone gets a message instead.
        UseWatchFolder = _settings.UseWatchFolder;
    }

    /// <summary>Stops the watch, if any, and starts it again with the current choices.</summary>
    /// <param name="askIfMissing">Ask for the folder when none is chosen (the user just turned it on).</param>
    private void RestartWatching(bool askIfMissing)
    {
        StopWatching();
        if (!UseWatchFolder) return;

        if (string.IsNullOrWhiteSpace(WatchFolder) && askIfMissing && _dialogs.AskFolder(null) is { } chosen) WatchFolder = chosen;
        if (string.IsNullOrWhiteSpace(WatchFolder) || !Directory.Exists(WatchFolder))
        {
            if (!string.IsNullOrWhiteSpace(WatchFolder))
                ShowWarning(() => Strings.Msg_WatchFolder_Title, () => Text.Format(Strings.Msg_WatchFolder_Missing, WatchFolder ?? ""));
            UseWatchFolder = false;
            return;
        }
        if (InboxPaths.Overlap(WatchFolder, SaveFolder))
        {
            ShowWarning(() => Strings.Msg_WatchFolder_Title, () => Strings.Msg_WatchFolder_Overlap);
            UseWatchFolder = false;
            return;
        }

        _toldNoSaveFolder = false;
        _inboxWatch = _inbox.Watch(WatchFolder, OnInboxFileAsync);
        _logger.LogInformation("Watching {Folder} for scans", WatchFolder);
    }

    /// <summary>Stops watching; called when the option is turned off and when the app closes.</summary>
    public void StopWatching()
    {
        _inboxWatch?.Dispose();
        _inboxWatch = null;
    }

    /// <summary>A complete file arrived (on a background thread): bring it in on the UI thread.</summary>
    private Task<InboxOutcome> OnInboxFileAsync(InboxFile file, CancellationToken ct) =>
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() => BringInAsync(file, ct)).Task.Unwrap();

    /// <summary>
    /// Waits until nothing else runs, then brings the file in and saves it in the save folder like "Scan to
    /// folder": with the profile its subfolder is named after, if any. Ends with a notification when the
    /// window is not in front.
    /// </summary>
    private async Task<InboxOutcome> BringInAsync(InboxFile file, CancellationToken ct)
    {
        // A scan or a save in the window comes first; the file waits in the folder meanwhile.
        while (IsBusy || !_ready.Task.IsCompleted) await Task.Delay(TimeSpan.FromSeconds(2), ct);

        if (!Directory.Exists(SaveFolder) || InboxPaths.Overlap(WatchFolder ?? "", SaveFolder))
        {
            if (!_toldNoSaveFolder) ShowWarning(() => Strings.Msg_WatchFolder_Title, () => Strings.Msg_WatchFolder_NoSaveFolder);
            _toldNoSaveFolder = true;
            return InboxOutcome.Kept;
        }

        var key = InboxPaths.ProfileFor(file.Subfolder,
            Profiles.Where(p => p.Value is not null).Select(p => (ProfileKey(p.Value!), p.Text)));
        var profile = key is null ? null : Profiles.Select(p => p.Value).FirstOrDefault(p => p is not null && ProfileKey(p) == key);

        var outcome = InboxOutcome.Kept;
        _saveSource = SaveSource.Folder;
        try
        {
            if (profile is null) outcome = await ImportToFolderAsync(file.Path);
            else await WithProfileAsync(profile, async () => outcome = await ImportToFolderAsync(file.Path));
        }
        finally
        {
            _saveSource = SaveSource.App;
        }
        HandsFreeScanFinished?.Invoke(this, EventArgs.Empty);
        return outcome;
    }

    /// <summary>Brings the file's pages in and writes them to the save folder, named and split as chosen.</summary>
    /// <returns>Imported when saved, Failed when the file cannot be read, Kept otherwise (cancelled, for instance).</returns>
    private async Task<InboxOutcome> ImportToFolderAsync(string path)
    {
        var outcome = InboxOutcome.Kept;
        var folder = SaveFolder;
        await RunAsync(() => Strings.Busy_FromFolder, async ct =>
        {
            // Like "Scan to folder": a list that is all saved is cleared (undoably), unsaved pages are kept out of the file.
            if (Pages.Count > 0 && !HasUnsavedPages) await _mediator.Send(new ClearDocumentCommand(), ct);
            var before = (await _mediator.Send(new GetDocumentQuery(), ct)).Pages.Select(p => p.Id).ToHashSet();
            try
            {
                await _mediator.Send(new ImportFilesCommand([path]), ct);
            }
            catch (DomainException)
            {
                outcome = InboxOutcome.Failed; // not a picture or PDF that can be read: out of the way, and the message says why
                throw;
            }

            var added = (await _mediator.Send(new GetDocumentQuery(), ct)).Pages.Select(p => p.Id).Where(id => !before.Contains(id)).ToList();
            if (added.Count == 0)
            {
                outcome = InboxOutcome.Failed;
                return;
            }
            IsBusyBlocking = true;
            SetBusyText(SaveBusyText());
            if (await WriteDocumentAsync(added, Split, folder, marksSaved: before.Count == 0, ct)) outcome = InboxOutcome.Imported;
        }, blocking: false);
        return outcome;
    }
}
