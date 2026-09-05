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

        // Q{n}-D deliberately does NOT wait for a tap the way the Guided Tutorial's T-07 does:
        // TrialRunner's real, spec-6.4 response window starts on its own schedule, entirely
        // independent of this narration coroutine (SessionController runs the two in parallel and
        // force-stops this one once the real trial completes - see NarrateReferenceThroughPrompt's
        // own comment below). A tap-gate would make the patient's measured response time include
        // however long it took them to notice and dismiss Dobby, which is not decision time. This
        // fixed, short, non-interactive hold-then-fade costs a small, predictable, non-patient-
        // dependent amount of screen time instead, then gets out of the way on its own.
        private const int PromptVisibleMs = 1000;
        private const int DialogueCloseAnimationMs = 250;

        public PracticeNarrator(DialogueController dialogue)
        {
            _dialogue = dialogue ?? throw new ArgumentNullException(nameof(dialogue));
        }

        public IEnumerator NarrateReferenceThroughPrompt(TierConfig cfg, float timeScale)
        {
            // Reference/Blank/Probe deliberately use the plain (instant-text) ShowAndHoldMs, not the
            // typewriter-effect ShowTypedAndHoldMs: their hold durations ARE cfg.ReferenceMs/BlankMs/
            // ProbeMs, the same TierConfig values TrialRunner uses for the real trial's stimulus
            // timing, so adding typing time on top would make practice run longer than what the
            // scored block actually presents. PracticePrompt has no such tie - PromptVisibleMs is
            // this class's own fixed, non-patient-dependent constant - so it types out safely.
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeReference, cfg.ReferenceMs, timeScale);
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeBlank, cfg.BlankMs, timeScale);
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeProbe, cfg.ProbeMs, timeScale);

            yield return _dialogue.ShowTypedAndHoldMs(MascotDialogueStrings.PracticePrompt, PromptVisibleMs, timeScale);
            yield return _dialogue.HideAnimated(DialogueCloseAnimationMs, timeScale);
            // Holds hidden here indefinitely — the caller (SessionController) stops this coroutine
            // once the real trial actually completes, since real response time varies per player.
        }

        public IEnumerator ShowFeedback(TrialOutcome outcome, TierConfig cfg, float timeScale)
        {
            // Plain ShowAndHoldMs, not the typewriter-effect ShowTypedAndHoldMs: SessionController
            // runs this concurrently with its own cfg.FeedbackMs-long wait and documents relying on
            // both finishing at exactly that duration (see its comment above the StartCoroutine call
            // here) - adding typing time on top would make SessionController's StopCoroutine cut this
            // off mid-hold (or, on a short tier, mid-type) instead of letting it finish on its own.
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
