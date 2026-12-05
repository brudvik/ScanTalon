using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Domain;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Controls;

namespace ScanTalon.App.ViewModels;

// The busy state while something runs, and the message bar at the bottom of the window.
public sealed partial class MainViewModel
{
    /// <summary>Cancels the running operation; null when nothing runs.</summary>
    private CancellationTokenSource? _cts;

    /// <summary>The text the operation started with, e.g. "Scanning …"; progress texts are built on it.</summary>
    private Func<string> _busyLabel = () => "";

    /// <summary>The current busy text, which progress messages replace.</summary>
    private Func<string> _busyText = () => "";

    private Func<string> _infoTitle = () => "";
    private Func<string> _infoMessage = () => "";

    /// <summary>True while an operation runs; disables the commands that would interfere.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand),
        nameof(SaveCommand), nameof(SaveAsCommand), nameof(ClearCommand), nameof(CancelCommand), nameof(RefreshScannersCommand),
        nameof(ConnectManualCommand), nameof(StraightenPageCommand), nameof(CancelDuplexCommand), nameof(ImportCommand), nameof(CropPhotosCommand), nameof(UndoCommand), nameof(RedoCommand), nameof(TurnPagesUprightCommand),
        nameof(AppendToPdfCommand), nameof(WhitenPaperCommand), nameof(BlackAndWhiteCommand), nameof(SaveSelectedCommand),
        nameof(CopyTextCommand), nameof(SaveTextCommand), nameof(EmailCommand), nameof(PrintCommand),
        nameof(StartCropCommand), nameof(StartEraseCommand), nameof(ApplyMarkingCommand), nameof(ScanToFolderCommand),
        nameof(RemovePunchHolesCommand))]
    public partial bool IsBusy { get; set; }

    /// <summary>What is going on, e.g. "Scanning – 3 pages so far …".</summary>
    public string BusyText => _busyText();

    /// <summary>True when the busy state should cover the center view; false shows progress in the status bar only.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RotateLeftCommand), nameof(RotateRightCommand), nameof(DeletePageCommand),
        nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(RotateAllCommand))]
    public partial bool IsBusyBlocking { get; set; }

    /// <summary>Whether the message bar is showing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastSavedFile), nameof(HasInfoAction))]
    public partial bool IsInfoOpen { get; set; }

    /// <summary>Title of the message.</summary>
    public string InfoTitle => _infoTitle();

    /// <summary>Text of the message.</summary>
    public string InfoMessage => _infoMessage();

    /// <summary>Color and icon of the message bar.</summary>
    [ObservableProperty]
    public partial InfoBarSeverity InfoSeverity { get; set; }

    private void SetBusyText(Func<string> text)
    {
        _busyText = text;
        OnPropertyChanged(nameof(BusyText));
    }

    /// <summary>
    /// Runs <paramref name="action"/> as the one operation in progress: shows the busy state, makes it
    /// cancellable, and turns failures into messages. Only one operation runs at a time.
    /// </summary>
    /// <param name="busyText">The text to show while it runs.</param>
    /// <param name="action">The work; gets a token that the Cancel button triggers.</param>
    /// <param name="blocking">
    /// True covers the center view (preview, saving). False only shows progress in the status bar,
    /// so the pages can be watched as they arrive.
    /// </param>
    private async Task RunAsync(Func<string> busyText, Func<CancellationToken, Task> action, bool blocking = true)
    {
        if (IsBusy) return;
        _cts = new CancellationTokenSource();
        _busyLabel = busyText;
        SetBusyText(busyText);
        IsBusyBlocking = blocking;
        IsBusy = true;
        try
        {
            await action(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            ShowInfo(() => Strings.Msg_Cancelled_Title, () => Strings.Msg_Cancelled);
        }
        catch (DomainException ex)
        {
            // Expected problems (empty feeder, busy scanner, …): a warning in the user's language, with a
            // button that does what usually helps ("Try again", "Scan from the glass").
            ShowMessage(() => Strings.Msg_Failed_Title, () => Text.Error(ex), InfoBarSeverity.Warning,
                ActionFor(ex.Code, () => RunAsync(busyText, action, blocking)));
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

    /// <summary>Logs an unexpected error and tells the user; also used for errors nothing else caught.</summary>
    public void ShowError(Exception ex)
    {
        _logger.LogError(ex, "Error in the user interface");
        // A domain error has a translated text; for anything else the technical message is the best there is.
        ShowMessage(() => Strings.Msg_Error_Title, () => ex is DomainException domain ? Text.Error(domain) : ex.Message, InfoBarSeverity.Error);
    }

    private void ShowWarning(Func<string> title, Func<string> message) => ShowMessage(title, message, InfoBarSeverity.Warning);

    private void ShowInfo(Func<string> title, Func<string> message) => ShowMessage(title, message, InfoBarSeverity.Informational);

    private void ShowSuccess(Func<string> title, Func<string> message) => ShowMessage(title, message, InfoBarSeverity.Success);

    /// <summary>Opens the message bar. Title and text are kept as functions, so they follow a language change.</summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The text.</param>
    /// <param name="severity">Colour and icon.</param>
    /// <param name="action">A button in the message ("Undo", "Try again"), or null for none.</param>
    private void ShowMessage(Func<string> title, Func<string> message, InfoBarSeverity severity, MessageAction? action = null)
    {
        IsSavedMessage = false;
        _infoTitle = title;
        _infoMessage = message;
        _infoAction = action;
        OnPropertyChanged(nameof(InfoTitle));
        OnPropertyChanged(nameof(InfoMessage));
        OnPropertyChanged(nameof(InfoActionText));
        OnPropertyChanged(nameof(HasInfoAction));
        InfoSeverity = severity;
        IsInfoOpen = true;
    }

    private void CloseInfo() => IsInfoOpen = false;
}
