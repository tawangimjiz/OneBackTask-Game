using OneBack.Core;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>Which mark ScreenRefs.FeedbackCheckMark/FeedbackCrossMark/FeedbackIcon shows for
    /// an outcome - see TrialRunner.SetFeedback.</summary>
    public enum FeedbackKind
    {
        Correct,
        Wrong,
        Neutral,
    }

    /// <summary>
    /// Background colour of the feedback icon badge (ScreenRefs.FeedbackIconBadge) - the THIRD
    /// cue spec 8.8 asks for alongside the mark (tick/cross, or FeedbackIcon's glyph for a
    /// neutral outcome) and the sentence (Strings.FeedbackFor), never colour alone.
    ///
    /// Deliberately FIXED in both themes, same as ButtonFill/DialogueBox/card sprites - see
    /// ThemeApplier's own comment for why interactive/floating chrome does not repaint with the
    /// theme.
    ///
    /// Neutral covers Omission, Anticipation and Invalidated for the same reason
    /// Strings.FeedbackFor does not call any of them "wrong" - see that method's own comment.
    /// </summary>
    public static class FeedbackPalette
    {
        public static readonly Color Correct = new Color(0.16f, 0.66f, 0.29f);
        public static readonly Color Wrong = new Color(0.85f, 0.20f, 0.16f);
        public static readonly Color Neutral = new Color(0.45f, 0.47f, 0.55f);

        public static FeedbackKind KindFor(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return FeedbackKind.Correct;
                case TrialOutcome.Omission:
                case TrialOutcome.Anticipation:
                case TrialOutcome.Invalidated:
                    return FeedbackKind.Neutral;
                default:
                    return FeedbackKind.Wrong;
            }
        }

        public static Color For(TrialOutcome outcome)
        {
            switch (KindFor(outcome))
            {
                case FeedbackKind.Correct: return Correct;
                case FeedbackKind.Wrong: return Wrong;
                default: return Neutral;
            }
        }
    }
}
