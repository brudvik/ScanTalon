using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ScanTalon.App.ViewModels;

/// <summary>
/// One item in a group of menu items where exactly one is ticked, such as the languages in the
/// View menu.
/// </summary>
/// <remarks>
/// A menu item bound straight to an option could not know whether it is the chosen one, so each
/// item gets this wrapper with its own <see cref="IsSelected"/> and <see cref="SelectCommand"/>.
/// The menu items leave <c>IsCheckable</c> off and only show <see cref="IsSelected"/>; otherwise a
/// click would untick the chosen item, and a group of choices can never be empty.
/// </remarks>
/// <typeparam name="T">The type of the value behind the choice, e.g. a language.</typeparam>
public sealed partial class ChoiceViewModel<T> : ObservableObject, IOption
{
    /// <summary>Creates the item for <paramref name="option"/>; <paramref name="select"/> is called when it is clicked.</summary>
    public ChoiceViewModel(Option<T> option, Action<ChoiceViewModel<T>> select)
    {
        Option = option;
        SelectCommand = new RelayCommand(() => select(this));
    }

    /// <summary>The option this item stands for.</summary>
    public Option<T> Option { get; }

    /// <summary>The text of the option, so the shared option template can show it in the current language.</summary>
    public string Text => Option.Text;

    /// <summary>True for the chosen item; shown as a tick.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Makes this item the chosen one.</summary>
    public IRelayCommand SelectCommand { get; }

    /// <summary>The text, for screen readers and keyboard search.</summary>
    public override string ToString() => Text;
}
