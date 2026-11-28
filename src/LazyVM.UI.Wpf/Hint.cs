using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LazyVM.UI.Wpf;

/// <summary>
/// One hint for everyone (#555): the same text is the element's tooltip, shown
/// when the pointer rests on it or keyboard focus reaches it, and its help
/// text, which Narrator reads.
/// </summary>
public static class Hint
{
    /// <summary>The widest a tooltip grows before its text wraps, so it stays on screen at high zoom.</summary>
    private const double _MAX_WIDTH = 320;

    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Hint), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element)
    {
        return (string?)element.GetValue(TextProperty);
    }

    public static void SetText(DependencyObject element, string? value)
    {
        element.SetValue(TextProperty, value);
    }

    private static void OnTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is string { Length: > 0 } text)
        {
            element.SetValue(ToolTipService.ToolTipProperty, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = _MAX_WIDTH });
            AutomationProperties.SetHelpText(element, text);
        } else
        {
            element.ClearValue(ToolTipService.ToolTipProperty);
            element.ClearValue(AutomationProperties.HelpTextProperty);
        }
    }
}
