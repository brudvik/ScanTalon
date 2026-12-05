using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;

namespace ScanTalon.App.ViewModels;

// Turning pages whose text lies upside down or sideways: after each scan, or for the whole document.
public sealed partial class MainViewModel
{
    /// <summary>After each scan, turn pages whose text is upside down or sideways (needs an OCR language).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOcrLanguage))]
    public partial bool TurnUpright { get; set; }

    partial void OnTurnUprightChanged(bool value) => _settings.TurnUpright = value;

    /// <summary>True when the next scan turns pages upright: the switch is on and Windows can read text.</summary>
    private bool TurnsUpright => TurnUpright && HasOcr && SelectedOcrLanguage is not null;

    /// <summary>Reads every page and turns those whose text is upside down or sideways.</summary>
    [RelayCommand(CanExecute = nameof(CanTurnUpright))]
    private Task TurnPagesUprightAsync() => RunAsync(() => Strings.Busy_TurningUpright, async ct =>
    {
        var turned = await _mediator.Send(new TurnUprightCommand(SelectedOcrLanguage!.Tag), ct);
        if (turned == 0) ShowInfo(() => Strings.Msg_AllUpright_Title, () => Strings.Msg_AllUpright);
        else ShowUndoable(() => Strings.Msg_TurnedUpright_Title,
            () => Text.Plural(turned, null, Strings.Msg_TurnedUpright_One, Strings.Msg_TurnedUpright_Many));
    });

    private bool CanTurnUpright() => HasPages && HasOcr && SelectedOcrLanguage is not null && !IsBusy;
}
