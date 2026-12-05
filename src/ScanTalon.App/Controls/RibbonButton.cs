using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace ScanTalon.App.Controls;

/// <summary>How much room a <see cref="RibbonButton"/> takes.</summary>
public enum RibbonButtonSize
{
    /// <summary>A tall button with a 24 px icon above its label, for the main command of a group.</summary>
    Large,

    /// <summary>A one-line button with a 16 px icon left of its label; three fit above each other.</summary>
    Small
}

/// <summary>
/// A button in the ribbon: a Fluent icon and a short label, drawn flat until the mouse is over it.
/// </summary>
/// <remarks>
/// <para>
/// WPF-UI has no ribbon, and the classic WPF ribbon does not match the Fluent look, so the ribbon is
/// built from these buttons and the <c>RibbonGroup</c> style (Themes/Ribbon.xaml). The template lives
/// in an implicit style there; this class only adds the properties the template shows.
/// </para>
/// <para>
/// The label is also the name screen readers announce, unless an explicit
/// <see cref="AutomationProperties.NameProperty"/> is set. Tooltips show on disabled buttons too, so a
/// user can find out what a greyed-out command would do.
/// </para>
/// </remarks>
public class RibbonButton : System.Windows.Controls.Button
{
    /// <summary>Identifies the <see cref="Symbol"/> property.</summary>
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(
        nameof(Symbol), typeof(SymbolRegular), typeof(RibbonButton), new PropertyMetadata(SymbolRegular.Empty));

    /// <summary>Identifies the <see cref="Label"/> property.</summary>
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(RibbonButton), new PropertyMetadata("", OnLabelChanged));

    /// <summary>Identifies the <see cref="Size"/> property.</summary>
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(RibbonButtonSize), typeof(RibbonButton), new PropertyMetadata(RibbonButtonSize.Large));

    /// <summary>Identifies the <see cref="IsAccent"/> property.</summary>
    public static readonly DependencyProperty IsAccentProperty = DependencyProperty.Register(
        nameof(IsAccent), typeof(bool), typeof(RibbonButton), new PropertyMetadata(false));

    /// <summary>Lets tooltips appear on disabled buttons, for every ribbon button.</summary>
    static RibbonButton()
    {
        ToolTipService.ShowOnDisabledProperty.OverrideMetadata(typeof(RibbonButton), new FrameworkPropertyMetadata(true));
    }

    /// <summary>The Fluent icon, e.g. <c>Scan24</c>.</summary>
    public SymbolRegular Symbol
    {
        get => (SymbolRegular)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    /// <summary>The short text under (large) or next to (small) the icon.</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Large (icon above the label) or small (icon left of the label).</summary>
    public RibbonButtonSize Size
    {
        get => (RibbonButtonSize)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>Draws the icon in the accent color, to point out the command most people want next.</summary>
    public bool IsAccent
    {
        get => (bool)GetValue(IsAccentProperty);
        set => SetValue(IsAccentProperty, value);
    }

    /// <summary>Keeps the accessible name in step with the label, which changes with the language.</summary>
    private static void OnLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var button = (RibbonButton)d;
        if (button.ReadLocalValue(AutomationProperties.NameProperty) is string current && current != e.OldValue as string)
            return; // set explicitly by the markup; leave it alone
        button.SetValue(AutomationProperties.NameProperty, e.NewValue);
    }
}
