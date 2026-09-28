using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// The two colors a theme actually changes: the screen background, and the text that sits
    /// directly on it. Deliberately NOT a bigger role set - see ThemeApplier's own comment for why
    /// buttons, DialogueBox and card sprites stay the same color in both themes.
    /// </summary>
    public readonly struct ThemeColors
    {
        public readonly Color Background;
        public readonly Color TextPrimary;

        public ThemeColors(Color background, Color textPrimary)
        {
            Background = background;
            TextPrimary = textPrimary;
        }
    }

    public static class ThemePalette
    {
        /// <summary>The default (structure.md open item pending review, but this is the shipped
        /// default per this session's own instruction). Warm off-white, dark ink text - the
        /// inverse of Dark below, chosen so switching themes reads as a clean swap rather than two
        /// unrelated palettes.</summary>
        public static ThemeColors Light { get; } = new ThemeColors(
            background: new Color(0.953f, 0.949f, 0.933f, 1f), // #F3F2EE
            textPrimary: new Color(0.12f, 0.12f, 0.15f, 1f));

        /// <summary>Matches the dark navy this app already shipped with before theming existed -
        /// switching to Dark must not look like a regression from what every earlier screenshot in
        /// this project already showed.</summary>
        public static ThemeColors Dark { get; } = new ThemeColors(
            background: new Color(0.05f, 0.06f, 0.10f, 1f),
            textPrimary: Color.white);

        public static ThemeColors For(Theme theme) => theme == Theme.Dark ? Dark : Light;
    }
}
