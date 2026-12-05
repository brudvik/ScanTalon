using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Scanning.Commands;

namespace ScanTalon.App.ViewModels;

// The scan commands: single-sided scans (glass or feeder) and the two passes of a duplex scan.
public sealed partial class MainViewModel
{
    /// <summary>True between the two passes of a duplex scan: the fronts are in, the backs are awaited.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanBacksCommand), nameof(CancelDuplexCommand))]
    [NotifyPropertyChangedFor(nameof(PendingFrontsText))]
    public partial bool IsAwaitingBacks { get; set; }

    /// <summary>How many front sides wait for their backs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PendingFrontsText))]
    public partial int PendingFronts { get; set; }

    /// <summary>"3 front sides waiting for their backs".</summary>
    public string PendingFrontsText => Text.Format(Text.Plural(PendingFronts, null, Strings.Duplex_PendingOne, Strings.Duplex_Pending), PendingFronts);

    private bool CanScanAtAll() => !IsBusy && Capabilities is not null && SelectedSource is not null;

    /// <summary>"Scan": anything but a two-pass duplex scan, which has its own two commands.</summary>
    private bool CanScanSingle() => CanScanAtAll() && !IsDuplexMode;

    private bool CanScanFronts() => CanScanAtAll() && IsDuplexMode;

    private bool CanScanBacks() => CanScanFronts() && IsAwaitingBacks;

    /// <summary>
    /// Scans one page from the glass, or every sheet in the feeder (both sides at once with a two-sided
    /// feeder). Pages appear in the list as they arrive, so progress is shown in the status bar only.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanScanSingle))]
    private Task ScanAsync()
    {
        Func<string> busy = IsOnePassDuplex ? () => Strings.Busy_ScanDuplex
            : IsFeeder ? () => Strings.Busy_ScanFeeder
            : () => Strings.Busy_Scan;
        return RunAsync(busy, async ct =>
        {
            var command = new ScanPagesCommand(SelectedScanner!.BaseUri, BuildSettings(), CurrentScanOptions(), RotateBacks180);
            var before = await PagesBeforeGlassScanAsync(ct);
            var result = await _mediator.Send(command, ct);
            CloseInfo();
            if (await CutOutPhotosAfterScanAsync(before, ct)) return; // that message says what happened

            // A single page from the glass needs no message: it is right there in the list.
            var summary = PostProcessingSummary(result);
            if (result.PagesScanned > 1 || summary is not null)
            {
                ShowSuccess(() => Strings.Msg_Done_Title,
                    () => $"{Text.Format(Strings.Msg_PagesScanned, Text.Pages(result.PagesScanned))} {summary}".Trim());
            }
        }, blocking: false);
    }

    /// <summary>First duplex pass: scans the fronts and tells the user how to turn the stack.</summary>
    [RelayCommand(CanExecute = nameof(CanScanFronts))]
    private Task ScanFrontsAsync() => RunAsync(() => Strings.Busy_ScanFronts, async ct =>
    {
        var result = await _mediator.Send(new ScanDuplexFrontsCommand(SelectedScanner!.BaseUri, BuildSettings(), CurrentScanOptions()), ct);
        ShowInfo(() => Strings.Msg_TurnStack_Title, () => Text.Format(Strings.Msg_TurnStack, result.PagesScanned));
    }, blocking: false);

    /// <summary>Second duplex pass: scans the turned stack; the backs are merged in after their fronts.</summary>
    [RelayCommand(CanExecute = nameof(CanScanBacks))]
    private Task ScanBacksAsync() => RunAsync(() => Strings.Busy_ScanBacks, async ct =>
    {
        var result = await _mediator.Send(
            new ScanDuplexBacksCommand(SelectedScanner!.BaseUri, BuildSettings(), RotateBacks180, CurrentScanOptions()), ct);
        var summary = PostProcessingSummary(result);
        if (result.Mismatch is { } mismatch)
        {
            ShowWarning(() => Strings.Msg_CheckOrder_Title,
                () => $"{Text.Format(Strings.Msg_DuplexMismatch, mismatch.Fronts, mismatch.Backs)} {summary}".Trim());
        }
        else
        {
            ShowSuccess(() => Strings.Msg_DuplexDone_Title,
                () => $"{Text.Format(Strings.Msg_DuplexDone, result.PagesScanned)} {summary}".Trim());
        }
    }, blocking: false);

    /// <summary>Stops waiting for backs; the fronts stay as single-sided pages.</summary>
    [RelayCommand(CanExecute = nameof(CanCancelDuplex))]
    private async Task CancelDuplexAsync()
    {
        await _mediator.Send(new CancelDuplexCommand());
        CloseInfo();
    }

    /// <summary>Not while the backs are being scanned: the merge at the end would then find no batch and discard them.</summary>
    private bool CanCancelDuplex() => IsAwaitingBacks && !IsBusy;

    /// <summary>
    /// Cancels what is running (Esc). The scanner job is ended in the background, so this returns at
    /// once. When nothing runs, Esc leaves the crop marker or closes the search bar instead.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        if (!IsBusy)
        {
            // Esc closes what is open on top of the page, the crop marker first.
            if (IsMarking) IsMarking = false;
            else CloseSearch();
            return;
        }
        if (_cts is null || _cts.IsCancellationRequested) return;
        SetBusyText(() => Strings.Busy_Cancelling);
        _cts.Cancel();
    }

    private bool CanCancel() => IsBusy || IsMarking || IsSearchOpen;

    /// <summary>Shows "Scanning … – 3 pages so far …" while pages come in.</summary>
    public void Receive(ScanProgressMessage message)
    {
        if (!IsBusy || _cts?.IsCancellationRequested == true) return;
        var label = _busyLabel;
        SetBusyText(() => Text.Format(Strings.Busy_Progress, label().TrimEnd(' ', '…'), Text.Pages(message.PagesScanned)));
    }
}
