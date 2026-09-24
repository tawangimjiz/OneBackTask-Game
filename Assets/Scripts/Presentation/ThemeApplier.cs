using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// Repaints every screen for AppSettings.CurrentTheme - called once at boot and again every
    /// time the Home screen's theme toggle flips it.
    ///
    /// Deliberately touches only TWO things: each screen's own "ThemeBackground" rect, and the
    /// TMP_Text that sits directly on that background. Everything else keeps a FIXED color in
    /// both themes, on purpose:
    ///   - Buttons (Yes/No, tier picker, Ready, Skip, how-to-play, the two setting toggles) stay
    ///     the same dark chrome with white labels in both themes. Making the button ITSELF flip
    ///     light/dark would mean the label also has to flip dark/light to stay readable, doubling
    ///     the color logic for a change nobody asked for - "light mode" here means the page
    ///     background and body text, not the interactive chrome sitting on top of it.
    ///   - DialogueBox (Dobby's box) and SkipConfirmPanel (the skip confirmation modal) are their
    ///     own dark floating panels, excluded by subtree so their white text is never repainted
    ///     dark-on-dark by a light-theme sweep.
    ///   - Card sprites (CardImage, InstructionsExampleCards) are never tinted at all - see
    ///     CardView.Opaque - so there is nothing for a theme to change there; the tarot art itself
    ///     is not being re-colored by this or by anything else.
    /// </summary>
    public static class ThemeApplier
    {
        private const string BackgroundChildName = "ThemeBackground";

        public static void Apply(ScreenRefs refs)
        {
            if (refs == null) return;

            var palette = ThemePalette.For(AppSettings.CurrentTheme);

            foreach (var screen in new[]
                     {
                         refs.BootScreen, refs.InstructionsScreen, refs.ReadyScreen,
                         refs.TrialScreen, refs.SummaryScreen, refs.ErrorScreen,
                     })
            {
                if (screen == null) continue;
                ApplyToScreen(screen, refs, palette);
            }
        }

        private static void ApplyToScreen(GameObject screen, ScreenRefs refs, ThemeColors palette)
        {
            var background = screen.transform.Find(BackgroundChildName);
            if (background != null)
            {
                var image = background.GetComponent<Image>();
                if (image != null) image.color = palette.Background;
            }

            foreach (var text in screen.GetComponentsInChildren<TMP_Text>(true))
            {
                if (IsExcluded(text.transform, refs)) continue;
                text.color = palette.TextPrimary;
            }
        }

        private static bool IsExcluded(Transform t, ScreenRefs refs)
        {
            if (t.GetComponentInParent<Button>(true) != null) return true;
            if (refs.DialogueBox != null && t.IsChildOf(refs.DialogueBox.transform)) return true;
            if (refs.SkipConfirmPanel != null && t.IsChildOf(refs.SkipConfirmPanel.transform)) return true;
            return false;
        }
    }
}
