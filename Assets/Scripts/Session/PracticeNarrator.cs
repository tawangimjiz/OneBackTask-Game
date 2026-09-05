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
            // All four beats type out (ShowTypedAndHoldMs), including Reference/Blank/Probe, whose
            // hold durations ARE cfg.ReferenceMs/BlankMs/ProbeMs - the same TierConfig values
            // TrialRunner uses for the real trial's stimulus timing - so typing time on top means
            // Dobby's line can now finish a little after TrialRunner has already moved the actual
            // card on to its next phase. Accepted deliberately: this narration was already only
            // "best-effort visual sync, not frame-locked" (class comment above), practice trials now
            // have no response deadline of their own to protect (TrialRunner.Run's
            // unlimitedResponseTime, set by SessionController only for practice), and the whole
            // sequence below still finishes and hides well before a patient's own answer in the
            // common case - it only ever gets cut short early by SessionController's StopCoroutine
            // once the real trial actually completes, never by running too long.
            yield return _dialogue.ShowTypedAndHoldMs(MascotDialogueStrings.PracticeReference, cfg.ReferenceMs, timeScale);
            yield return _dialogue.ShowTypedAndHoldMs(MascotDialogueStrings.PracticeBlank, cfg.BlankMs, timeScale);
            yield return _dialogue.ShowTypedAndHoldMs(MascotDialogueStrings.PracticeProbe, cfg.ProbeMs, timeScale);

            yield return _dialogue.ShowTypedAndHoldMs(MascotDialogueStrings.PracticePrompt, PromptVisibleMs, timeScale);
            yield return _dialogue.HideAnimated(DialogueCloseAnimationMs, timeScale);
            // Holds hidden here indefinitely — the caller (SessionController) stops this coroutine
            // once the real trial actually completes, since real response time varies per player.
        }

        public IEnumerator ShowFeedback(TrialOutcome outcome, TierConfig cfg, float timeScale)
        {
            // ShowTypedAndHoldMs here too. SessionController runs this concurrently with its own
            // cfg.FeedbackMs-long wait and StopCoroutine's this coroutine once that elapses (see its
            // comment above the StartCoroutine call) - typing time pushes this coroutine's OWN total
            // past cfg.FeedbackMs, but every feedback line types out well within that window (the
            // longest is under 1s of typing against a 2s FeedbackMs default), so in practice the text
            // finishes typing and then just sits fully visible - exactly as before - until that same
            // external StopCoroutine fires. It is that external cap, not this coroutine finishing on
            // its own, that keeps the coaching beat and this line disappearing together.
            yield return _dialogue.ShowTypedAndHoldMs(FeedbackLine(outcome), cfg.FeedbackMs, timeScale);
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
