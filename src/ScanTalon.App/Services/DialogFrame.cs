using System.Windows;
using System.Windows.Controls;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;

namespace ScanTalon.App.Services;

/// <summary>
/// Builds every dialog of the app on WPF-UI's message box with the same frame: a fixed width from a few sizes,
/// the spacing of a Fluent content dialog (24 pixels around, a larger title) and text aligned to the left.
/// </summary>
/// <remarks>
/// <para>
/// WPF-UI's message box puts its title and content 12 pixels in, centres content that is narrower than the
/// box and justifies every text block, so each dialog came out with its own left edge and wide gaps between
/// words. Its title and content margins are not properties, so they are set on the template's parts once it is
/// applied; the footer's spacing is the box's <see cref="Control.Padding"/>.
/// </para>
/// <para>
/// The views inside have no width of their own: they fill the width chosen here, so a dialog's size is decided
/// in one place.
/// </para>
/// </remarks>
internal static class DialogFrame
{
    /// <summary>Short messages, questions and the About box.</summary>
    public const double Small = 480;

    /// <summary>A form of a few fields, such as the start guide.</summary>
    public const double Medium = 580;

    /// <summary>A form with rows or wide fields, such as archive rules.</summary>
    public const double Large = 700;

    /// <summary>A list beside a form, or a table.</summary>
    public const double ExtraLarge = 900;

    /// <summary>The space between the edge of the dialog and its title, content and buttons.</summary>
    private const double Edge = 24;

    /// <summary>Creates a dialog with the app's frame; set its buttons and show it with <c>ShowDialogAsync</c>.</summary>
    /// <param name="title">The title, at the top left.</param>
    /// <param name="content">A view, or a text that is shown as a paragraph.</param>
    /// <param name="width">One of the sizes above.</param>
    public static WpfUiMessageBox Create(string title, object content, double width)
    {
        var box = new WpfUiMessageBox
        {
            Title = title,
            Content = Host(content),
            MinWidth = width,
            MaxWidth = width,
            Padding = new Thickness(Edge, 16, Edge, 20)
        };
        // The template is applied now, before the box measures itself to fit its content when shown: margins
        // changed later (on Loaded) are not counted, and the bottom of the content was cut off.
        box.ApplyTemplate();
        if (box.Template?.FindName("Title", box) is TextBlock heading)
        {
            heading.Margin = new Thickness(Edge, 20, 48, 0); // room for the close button on the right
            heading.FontSize = 20;
            heading.FontWeight = FontWeights.SemiBold;
        }
        if (box.Template?.FindName("ContentPresenter", box) is ContentPresenter body)
            body.Margin = new Thickness(Edge, 16, Edge, Edge);
        return box;
    }

    /// <summary>
    /// Wraps the content so its text blocks are aligned to the left: the message box's own style for text blocks
    /// justifies them, which spreads the words of short lines and of commands far apart. Wrapping is left to each
    /// text block, so the cells of a table keep to one line; a message given as text wraps.
    /// </summary>
    private static ContentControl Host(object content)
    {
        var host = new ContentControl
        {
            Focusable = false,
            IsTabStop = false,
            Content = content is string text ? new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } : content
        };
        var style = new Style(typeof(TextBlock), System.Windows.Application.Current.TryFindResource(typeof(TextBlock)) as Style);
        style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Left));
        host.Resources.Add(typeof(TextBlock), style);
        return host;
    }
}
