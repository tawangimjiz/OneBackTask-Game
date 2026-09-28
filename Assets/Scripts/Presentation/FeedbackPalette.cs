using OneBack.Core;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// Background colour of the feedback icon badge (ScreenRefs.FeedbackIconBadge) - the THIRD
    /// cue spec 8.8 asks for alongside the glyph (Strings.IconFor) and the sentence
    /// (Strings.FeedbackFor), never colour alone.
    ///
    /// Deliberately FIXED in both themes, same as ButtonFill/DialogueBox/card sprites - see
    /// ThemeApplier's own comment for why interactive/floating chrome does not repaint with the
    /// theme. Correct/Wrong mirror BuildMainGameScene's editor-only Positive/Negative constants;
    /// duplicated here because that script is Editor-only and unreachable at runtime.
    ///
    /// Neutral covers Omission, Anticipation and Invalidated for the same reason
    /// Strings.FeedbackFor does not call any of them "wrong" - see that method's own comment.
    /// </summary>
    public static class FeedbackPalette
    {
        public static readonly Color Correct = new Color(0.33f, 0.78f, 0.52f);
        public static readonly Color Wrong = new Color(0.92f, 0.45f, 0.45f);
        public static readonly Color Neutral = new Color(0.45f, 0.47f, 0.55f);

        public static Color For(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return Correct;
                case TrialOutcome.Omission:
                case TrialOutcome.Anticipation:
                case TrialOutcome.Invalidated:
                    return Neutral;
                default:
                    return Wrong;
            }
        }
    }
}
