using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using OneBack.Core;
using OneBack.Presentation;

namespace OneBack.Session
{
    /// <summary>
    /// The single interactive walkthrough (script T-01..T-09): teaches the one-back mechanic with
    /// its own demo card pair, retrying with a fresh pair on a wrong answer, before the real
    /// 4-trial Practice block begins. Never touches SequenceGenerator or the real deck/answer key.
    ///
    /// After T-02, asks the patient whether they've played before (see SkippedToScored) - a "yes"
    /// skips the rest of this class's own walkthrough entirely, straight to the scored trials.
    /// </summary>
    public sealed class GuidedTutorialRunner
    {
        private readonly DialogueController _dialogue;
        private readonly CardView _cardView;
        private readonly int _deckSize;
        private readonly PressOnsetTarget _yesPress;
        private readonly PressOnsetTarget _noPress;
        private readonly CanvasGroup _responsePanel;
        private readonly Func<int, int> _nextInt;
        private readonly Action<TrialOutcome?> _showFeedbackMark;

        public float TimeScale { get; set; } = 1f;

        /// <summary>
        /// True once Run() completes if the patient answered "yes" to TutorialHavePlayedBefore -
        /// meaning the rest of the walkthrough and the 4 Practice trials were both skipped. False
        /// (the default) covers both "answered no, ran the full walkthrough" and "Run() has not
        /// completed yet". This runner and Run() only ever execute inside
        /// SessionController.RunHowToPlayDemo now (the Guided Tutorial is no longer on the main
        /// session path at all), which reads this right after yielding on Run() to decide whether
        /// to still run RunBlock(practice: true) before returning to Home either way.
        /// </summary>
        public bool SkippedToScored { get; private set; }

        private bool _skipRequested;

        /// <summary>
        /// Signals a confirmed "yes" to the skip-tutorial confirmation (ScreenRefs.SkipButton,
        /// SessionController.HandleSkipButtonPress). Checked cooperatively after every tap-gated
        /// or timed beat below via CheckSkipAndFinish - never mid-wait for a real Yes/No answer -
        /// so this never needs to interrupt WaitForAnswer() the way an external StopCoroutine
        /// would, and so never risks leaking its event subscriptions or leaving ResponsePanel
        /// raycast-live. SessionController's own skip button is disabled while a real answer is
        /// pending for exactly this reason.
        /// </summary>
        public void RequestSkip() => _skipRequested = true;

        /// <summary>
        /// How long the dialogue box takes to fade out at T-07, after the player taps past the
        /// question and before the real Yes/No buttons appear underneath it - see
        /// DialogueController.HideAnimated. Scaled by TimeScale like every other tutorial delay.
        /// </summary>
        private const int DialogueCloseAnimationMs = 250;

        /// <summary>
        /// How long Dobby's very first line (T-01, the greeting) takes to fade and rise into view -
        /// see DialogueController.ShowAnimated. Only T-01 uses this; every later beat is a plain
        /// ShowAndWaitForAdvance so the tutorial's own pacing isn't slowed by a one-time entrance
        /// flourish repeating on every line.
        /// </summary>
        private const int GreetingEntranceAnimationMs = 400;

        public GuidedTutorialRunner(DialogueController dialogue, CardView cardView, int deckSize,
            PressOnsetTarget yesPress, PressOnsetTarget noPress, CanvasGroup responsePanel,
            Func<int, int> nextInt, Action<TrialOutcome?> showFeedbackMark = null)
        {
            _showFeedbackMark = showFeedbackMark;
            _dialogue = dialogue ?? throw new ArgumentNullException(nameof(dialogue));
            _cardView = cardView ?? throw new ArgumentNullException(nameof(cardView));
            if (deckSize < 2) throw new ArgumentOutOfRangeException(nameof(deckSize), deckSize,
                "Need at least 2 cards to draw a demo pair.");
            _deckSize = deckSize;
            _yesPress = yesPress ?? throw new ArgumentNullException(nameof(yesPress));
            _noPress = noPress ?? throw new ArgumentNullException(nameof(noPress));
            _responsePanel = responsePanel ?? throw new ArgumentNullException(nameof(responsePanel));
            _nextInt = nextInt ?? throw new ArgumentNullException(nameof(nextInt));
        }

        public IEnumerator Run()
        {
            SkippedToScored = false; // reset in case Run() is ever invoked more than once
            _skipRequested = false;
            _showFeedbackMark?.Invoke(null); // no stale badge before the first answer

            yield return _dialogue.ShowAnimatedAndWaitForAdvance(
                MascotDialogueStrings.TutorialGreeting, GreetingEntranceAnimationMs, TimeScale);
            if (CheckSkipAndFinish()) yield break;

            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialSelfIntro, TimeScale);
            if (CheckSkipAndFinish()) yield break;

            // "Have you played before?" - tap-gated like T-07, then the box fades out before the
            // real Yes/No buttons appear underneath it, same reasoning as T-07 below. Yes skips
            // everything else (see SkippedToScored's own doc comment); No falls through to
            // TutorialLeadIn, which IS the reply to a "no" answer.
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialHavePlayedBefore, TimeScale);
            yield return _dialogue.HideAnimated(DialogueCloseAnimationMs, TimeScale);
            OpenResponsePanel();

            Answer hasPlayedBefore = Answer.None;
            yield return WaitForAnswer(a => hasPlayedBefore = a);
            CloseResponsePanel();

            if (hasPlayedBefore == Answer.Yes)
            {
                SkippedToScored = true;
                _dialogue.Hide();
                yield break;
            }

            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialLeadIn, TimeScale);
            if (CheckSkipAndFinish()) yield break;

            int? previousReference = null;
            while (true)
            {
                var (referenceIndex, probeIndex, isMatch) = DrawDemoPair(previousReference);
                previousReference = referenceIndex;

                _cardView.ShowCard(referenceIndex);
                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialFirstCard, TimeScale);
                if (CheckSkipAndFinish()) yield break;

                _cardView.ShowBack();
                yield return _dialogue.ShowTypedAndHoldMs(MascotDialogueStrings.TutorialGap, 2000, TimeScale);
                if (CheckSkipAndFinish()) yield break;

                _cardView.ShowCard(probeIndex);
                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialSecondCard, TimeScale);
                if (CheckSkipAndFinish()) yield break;

                _cardView.ShowBack();

                // T-07: tap-gated like every other beat, then the box fades out before the real
                // Yes/No buttons appear underneath it - previously the box and the response panel
                // were shown at the same time, so the box visibly covered the buttons it had just
                // uncovered raycasting for.
                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialQuestion, TimeScale);
                yield return _dialogue.HideAnimated(DialogueCloseAnimationMs, TimeScale);
                OpenResponsePanel();

                Answer answer = Answer.None;
                yield return WaitForAnswer(a => answer = a);
                CloseResponsePanel();

                bool correct = (answer == Answer.Yes) == isMatch;
                _showFeedbackMark?.Invoke(isMatch
                    ? (correct ? TrialOutcome.Hit : TrialOutcome.Miss)
                    : (correct ? TrialOutcome.CorrectRejection : TrialOutcome.FalseAlarm));
                if (correct)
                {
                    yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialCorrect, TimeScale);
                    _showFeedbackMark?.Invoke(null);
                    break;
                }

                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialWrong, TimeScale);
                _showFeedbackMark?.Invoke(null);
                if (CheckSkipAndFinish()) yield break;
            }

            if (CheckSkipAndFinish()) yield break; // reached only via the loop's own `break` above

            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialReady, TimeScale);
            _dialogue.Hide();
        }

        /// <summary>
        /// Checked after every beat above. Returns true (and finishes Run() the same way a "yes"
        /// to TutorialHavePlayedBefore does) once RequestSkip() has been called; false otherwise.
        /// </summary>
        private bool CheckSkipAndFinish()
        {
            if (!_skipRequested) return false;
            SkippedToScored = true;
            _dialogue.Hide();
            return true;
        }

        // excludeReference is the previous attempt's reference card, or null on the first attempt.
        // A retry must draw a genuinely fresh pair -- see docs/practice-tutorial-script.md's
        // [^retry-pair] footnote -- so the reference alone is excluded here rather than the whole
        // prior pair: excluding it is sufficient to guarantee "not the same pair repeated", since
        // the probe is independently drawn (and independently excluded from equalling whichever
        // reference this call picks) right below.
        private (int reference, int probe, bool isMatch) DrawDemoPair(int? excludeReference)
        {
            int reference = excludeReference.HasValue
                ? DrawDifferentIndex(excludeReference.Value)
                : _nextInt(_deckSize);
            bool isMatch = _nextInt(2) == 0;
            int probe = isMatch ? reference : DrawDifferentIndex(reference);
            return (reference, probe, isMatch);
        }

        private int DrawDifferentIndex(int exclude)
        {
            int candidate;
            do { candidate = _nextInt(_deckSize); } while (candidate == exclude);
            return candidate;
        }

        private IEnumerator WaitForAnswer(Action<Answer> onAnswer)
        {
            Answer result = Answer.None;
            void OnYes(PressOnsetTarget _) => result = Answer.Yes;
            void OnNo(PressOnsetTarget _) => result = Answer.No;

            _yesPress.Pressed += OnYes;
            _noPress.Pressed += OnNo;

            while (result == Answer.None) yield return null;

            _yesPress.Pressed -= OnYes;
            _noPress.Pressed -= OnNo;
            onAnswer(result);
        }

        private void OpenResponsePanel()
        {
            _responsePanel.alpha = 1f;
            _responsePanel.interactable = true;
            _responsePanel.blocksRaycasts = true;
        }

        private void CloseResponsePanel()
        {
            _responsePanel.alpha = 0f;
            _responsePanel.interactable = false;
            _responsePanel.blocksRaycasts = false;
        }
    }
}
