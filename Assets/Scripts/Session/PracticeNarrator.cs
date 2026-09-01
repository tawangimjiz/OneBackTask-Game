using System;
using System.Collections;
using OneBack.Core;
using OneBack.Presentation;

namespace OneBack.Session
{
    /// <summary>
    /// Dialogue narration that runs alongside the 4 real (unscored) Practice trials — timed off the
    /// same TierConfig values TrialRunner uses, but entirely independent of it: TrialRunner is never
    /// modified or observed directly. Best-effort visual sync, not frame-locked.
    /// </summary>
    public sealed class PracticeNarrator
    {
        private readonly DialogueController _dialogue;

        public PracticeNarrator(DialogueController dialogue)
        {
            _dialogue = dialogue ?? throw new ArgumentNullException(nameof(dialogue));
        }

        public IEnumerator NarrateReferenceThroughPrompt(TierConfig cfg, float timeScale)
        {
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeReference, cfg.ReferenceMs, timeScale);
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeBlank, cfg.BlankMs, timeScale);
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeProbe, cfg.ProbeMs, timeScale);

            _dialogue.Show(MascotDialogueStrings.PracticePrompt);
            // Holds here indefinitely — the caller (SessionController) stops this coroutine once
            // the real trial actually completes, since real response time varies per player.
        }

        public IEnumerator ShowFeedback(TrialOutcome outcome, TierConfig cfg, float timeScale)
        {
            yield return _dialogue.ShowAndHoldMs(FeedbackLine(outcome), cfg.FeedbackMs, timeScale);
        }

        private static DialogueLine FeedbackLine(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return MascotDialogueStrings.FeedbackHit;
                case TrialOutcome.Miss:
                case TrialOutcome.FalseAlarm:
                    return MascotDialogueStrings.FeedbackMiss;
                case TrialOutcome.Omission:
                    return MascotDialogueStrings.FeedbackSlow;
                case TrialOutcome.Anticipation:
                    return MascotDialogueStrings.FeedbackFast;
                case TrialOutcome.Invalidated:
                    return MascotDialogueStrings.FeedbackSkip;
                default:
                    throw new ArgumentOutOfRangeException(nameof(outcome), outcome,
                        "Unmapped TrialOutcome for practice narration.");
            }
        }
    }
}
