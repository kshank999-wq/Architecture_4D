using System.Windows;

namespace Architecture4D.App.Icons;

/// <summary>
/// Puts a drawn <see cref="VxIcon"/> on a small ribbon button.
///
/// The small-button template historically drew its Tag as icon-font text, which only
/// works while the Tag holds a glyph. Buttons whose Tag carries a command name set
/// this instead and get real geometry; the rest keep the old glyph until they are
/// redrawn.
/// </summary>
public static class RibbonIcon
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.RegisterAttached("Kind", typeof(string), typeof(RibbonIcon),
            new PropertyMetadata(null));

    public static void SetKind(DependencyObject d, string value) => d.SetValue(KindProperty, value);
    public static string GetKind(DependencyObject d) => (string)d.GetValue(KindProperty);
}
