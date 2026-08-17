using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OneBack.Tests
{
    /// <summary>
    /// The trial runner is where the instrument's validity actually lives, so these tests are
    /// written to fail for a stated reason rather than to confirm that something ran.
    ///
    /// PlayMode because real coroutine time is the thing under test. Every one of them has been
    /// seen to fail: the blank gap, the reaction-time clock's start frame and the press-onset
    /// wiring were each mutated out of the runner and the named test went red before this file was
    /// committed.
    ///
    /// NOTE ON WaitForEndOfFrame: it appears nowhere here or in the runner. Unity's test framework
    /// throws "UnityTest yielded WaitForEndOfFrame, which is not evoked in batchmode", and every
    /// test in this project runs headless - so a runner built on it would leave spec 6.5 untested
    /// on the only platform the suite can reach.
    /// </summary>
    public class TrialRunnerTests
    {
        private GameObject _root;
        private ScreenRefs _refs;
        private TrialRunner _runner;
        private CardView _cardView;
        private CardCatalog _catalog;

        /// <summary>
        /// A minimal in-memory rig - no scene file needed. It mirrors the two things about the
        /// shipped scene that change behaviour: the response panel is saved OPEN (a CanvasGroup at
        /// its defaults), and the response targets carry BOTH a Button (for the colour tint) and a
        /// PressOnsetTarget (for the timing edge).
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("TestRig");

            _catalog = _root.AddComponent<CardCatalog>();
            _catalog.LoadNow();

            var canvasGo = new GameObject("Canvas", typeof(Canvas));
            canvasGo.transform.SetParent(_root.transform, false);

            var imageGo = new GameObject("Card", typeof(Image));
            imageGo.transform.SetParent(canvasGo.transform, false);

            var panelGo = new GameObject("Panel", typeof(CanvasGroup));
            panelGo.transform.SetParent(canvasGo.transform, false);

            var yesGo = new GameObject("Yes", typeof(Image), typeof(Button), typeof(PressOnsetTarget));
            yesGo.transform.SetParent(panelGo.transform, false);

            var noGo = new GameObject("No", typeof(Image), typeof(Button), typeof(PressOnsetTarget));
            noGo.transform.SetParent(panelGo.transform, false);

            _refs = _root.AddComponent<ScreenRefs>();
            _refs.CardImage = imageGo.GetComponent<Image>();
            _refs.ResponsePanel = panelGo.GetComponent<CanvasGroup>();
            _refs.Catalog = _catalog;
            _refs.YesButton = yesGo.GetComponent<Button>();
            _refs.NoButton = noGo.GetComponent<Button>();
            _refs.YesPress = yesGo.GetComponent<PressOnsetTarget>();
            _refs.NoPress = noGo.GetComponent<PressOnsetTarget>();

            // As BuildMainGameScene leaves it: a fresh CanvasGroup is alpha 1, interactable,
            // blocksRaycasts. Run() has to close it before anything else happens.
            _refs.ResponsePanel.alpha = 1f;
            _refs.ResponsePanel.interactable = true;
            _refs.ResponsePanel.blocksRaycasts = true;

            _cardView = _root.AddComponent<CardView>();
            _cardView.Bind(_refs.CardImage, _catalog);

            _runner = _root.AddComponent<TrialRunner>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private static TrialPlan Plan(bool isTarget) =>
            new TrialPlan(1, false, isTarget, false, referenceCardIndex: 4,
                          probeCardIndex: isTarget ? 4 : 11);

        /// <summary>
        /// Binds the runner to the rig for a tier. It makes nothing fast - the speed comes from
        /// TimeScaleForTests, set separately at each call site so the scale is visible where the
        /// tolerances that depend on it are written.
        /// </summary>
        private void BindTier(int tier) => _runner.Bind(_refs, TierConfig.ForTier(tier), _cardView);

        /// <summary>A pointer-DOWN on a response target: the edge spec 6.5 measures from.</summary>
        private static void PressDown(PressOnsetTarget target) =>
            target.OnPointerDown(new PointerEventData(EventSystem.current));

        /// <summary>
        /// Yielded before a press in any test that asserts a signal-detection outcome.
        ///
        /// A test that presses the instant IsAwaitingResponse goes true produces a real elapsed
        /// time of about one frame, and the runner classifies it as an Anticipation - correctly,
        /// per spec 6.6, because a sub-150 ms tap is a guess. That is behaviour to keep, not to
        /// assert around. 50 ms of REAL time clears the threshold at every scale used in this file
        /// (RT is real time divided by the scale, so 50 ms reports as 250-1000 ms here) while
        /// staying well inside the scaled 5000 ms response window.
        /// </summary>
        private static WaitForSecondsRealtime PastTheAnticipationThreshold() =>
            new WaitForSecondsRealtime(0.05f);

        // ---------------------------------------------------------------- spec 6.1: the blank gap

        [UnityTest]
        public IEnumerator TierOne_ShowsReferenceThenBlankThenProbe()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.05f;   // 20x faster

            var observed = new List<string>();
            _runner.OnPhaseChangedForTests = phase => observed.Add(phase);

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            // The blank between reference and probe is what stops a match trial from being
            // answerable off a visual non-event. Without it the screen does not change on a match,
            // and d-prime measures change detection instead of working memory. Spec 6.1.
            CollectionAssert.AreEqual(
                new[] { "reference", "blank", "probe", "prompt", "feedback" }, observed,
                "The Tier 1 phase order is wrong. If 'blank' is missing, a match trial shows the " +
                "same sprite twice with no transition and the patient can answer YES without " +
                "recalling anything - spec 6.1.");
        }

        [UnityTest]
        public IEnumerator TierTwo_ShowsProbeOnlyWithNoReferencePhase()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.05f;

            var observed = new List<string>();
            _runner.OnPhaseChangedForTests = phase => observed.Add(phase);

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            CollectionAssert.DoesNotContain(observed, "reference");
            CollectionAssert.AreEqual(new[] { "probe", "prompt", "feedback" }, observed);
        }

        /// <summary>
        /// Samples every frame rather than at the phase's leading edge, so this asserts the back
        /// was really on screen FOR the blank phase and not merely at the instant it was announced.
        /// It also checks the Image's sprite is the catalogue's card back, which is the spec 8.3
        /// requirement - IsShowingBack alone would be satisfied by an empty rect.
        /// </summary>
        [UnityTest]
        public IEnumerator DuringTheBlankPhaseTheCardBackIsShown()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.2f;

            string phase = null;
            _runner.OnPhaseChangedForTests = p => phase = p;

            int framesInBlank = 0;
            int framesShowingBack = 0;
            int framesShowingTheBackSprite = 0;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (result == null)
            {
                if (phase == "blank")
                {
                    framesInBlank++;
                    if (_cardView.IsShowingBack) framesShowingBack++;
                    if (ReferenceEquals(_refs.CardImage.sprite, _catalog.CardBack))
                        framesShowingTheBackSprite++;
                }

                if (_runner.IsAwaitingResponse) _runner.SubmitAnswer(Answer.Yes);
                yield return null;
            }

            Assert.Greater(framesInBlank, 0,
                "The blank phase was never observed for a whole frame. Either it does not exist " +
                "(spec 6.1) or it is shorter than one frame, which means it never renders.");
            Assert.AreEqual(framesInBlank, framesShowingBack,
                $"The card view was not showing the back on all {framesInBlank} frames of the " +
                "blank phase.");
            Assert.AreEqual(framesInBlank, framesShowingTheBackSprite,
                "The card Image was not displaying the catalogue's card back during the blank " +
                "phase. Spec 8.3: blank phases show card_back.png, not an empty rect, so there is " +
                "no layout jump for the patient to read as a cue.");
        }

        /// <summary>
        /// The phase hook has to fire AFTER the phase's visual state is applied, or a listener that
        /// samples at the leading edge silently reads the PREVIOUS phase. The plan's version of the
        /// blank test samples exactly there, so this is the ordering that test depends on.
        /// </summary>
        [UnityTest]
        public IEnumerator ThePhaseHookFiresAfterThePhasesVisualStateIsApplied()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.05f;

            bool backAtBlankLeadingEdge = false;
            int? cardAtProbeLeadingEdge = null;
            var plan = Plan(false);

            _runner.OnPhaseChangedForTests = p =>
            {
                if (p == "blank") backAtBlankLeadingEdge = _cardView.IsShowingBack;
                if (p == "probe") cardAtProbeLeadingEdge = _cardView.CurrentCardIndex;
            };

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(plan, r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.IsTrue(backAtBlankLeadingEdge,
                "At the instant the blank phase was announced the card back was not up yet, so " +
                "the announcement came before the sprite swap. Any test that samples inside the " +
                "phase-changed callback is then reading the reference phase's state.");
            Assert.AreEqual(plan.ProbeCardIndex, cardAtProbeLeadingEdge,
                "Same ordering problem on the probe phase.");
        }

        [UnityTest]
        public IEnumerator ProbePhaseShowsTheProbeCard()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.2f;

            int? probeShown = null;
            _runner.OnPhaseChangedForTests = phase =>
            {
                if (phase == "probe") probeShown = _cardView.CurrentCardIndex;
            };

            var plan = Plan(false);
            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(plan, r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.AreEqual(plan.ProbeCardIndex, probeShown);
        }

        /// <summary>Spec 6.1's trailing blank: the inter-trial gap is card-back, not a live card.</summary>
        [UnityTest]
        public IEnumerator TheCardBackIsShowingWhenTheTrialCompletes()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.05f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.IsTrue(_cardView.IsShowingBack,
                "A card was still face-up when the trial handed back. The next trial's first card " +
                "would then arrive from a face-up screen while every other card arrives from a " +
                "blank one - spec 6.1's trailing blank exists to stop exactly that asymmetry.");
        }

        // ------------------------------------------------- spec 6.5: when the clock starts and stops

        /// <summary>
        /// Spec 6.5: "clock starts on the frame the prompt ACTUALLY PAINTS, not when the logic
        /// fires." Unity renders a frame only after every Update has run, so the frame in which
        /// OpenPrompt() mutates the CanvasGroup is the frame the prompt first paints. A clock
        /// started in that same frame is running before the patient could have seen anything, and
        /// every RT in the session then carries the paint latency.
        ///
        /// This asserts the frame gap directly, which is the strongest claim a headless run can
        /// make: -nographics never rasterises anything, so no test on this platform can observe
        /// pixels. What it CAN observe is that a whole frame boundary separates the UI mutation
        /// from the clock start, and that is the mechanism spec 6.5 is asking for.
        /// </summary>
        [UnityTest]
        public IEnumerator TheReactionTimeClockDoesNotStartBeforeThePromptHasBeenRendered()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;

            int promptFrame = _runner.PromptOpenedFrameForTests;
            int clockFrame = _runner.ClockStartedFrameForTests;

            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.Greater(promptFrame, 0, "The prompt's frame was never recorded.");
            Assert.GreaterOrEqual(clockFrame, promptFrame + 1,
                $"The reaction-time clock started on frame {clockFrame}, and the prompt's UI state " +
                $"was set on frame {promptFrame}. They must not be the same frame: Unity renders a " +
                "frame after all Updates have run, so a clock started in the frame the CanvasGroup " +
                "was opened is already running before the prompt has painted, and every reaction " +
                "time in the session is inflated by the paint latency. Spec 6.5.");
        }

        [UnityTest]
        public IEnumerator AnsweringProducesAPositiveReactionTime()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return new WaitForSecondsRealtime(0.05f);
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.Greater(result.ResponseTimeMs, 0);
            Assert.AreEqual(TrialOutcome.Hit, result.Outcome);
        }

        /// <summary>
        /// Tier 1 spends 4800 ms presenting cards before the prompt opens. If the clock were
        /// started at the top of Run() instead of at the prompt, every Tier 1 RT would be about
        /// 4800 ms too large and every trial would look like a slow but valid response.
        ///
        /// The bound is deliberately loose. RT is real elapsed time divided by the scale, so at
        /// 0.1 a single frame of noise is reported as ten times its real length; a tight bound here
        /// would be a flaky test, not a stronger one.
        /// </summary>
        [UnityTest]
        public IEnumerator TheReactionTimeIsMeasuredFromThePromptNotFromTheTrialStart()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.1f;   // 1500 + 300 + 3000 ms of presentation -> 480 ms

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return new WaitForSecondsRealtime(0.02f);
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.Greater(result.ResponseTimeMs, 0);
            Assert.Less(result.ResponseTimeMs, 2500,
                $"Reported RT was {result.ResponseTimeMs} ms for a press made ~20 ms (scaled: " +
                "~200 ms) after the prompt opened. Tier 1 presents cards for 4800 ms before the " +
                "prompt, so a value in that region means the clock is being started at the trial " +
                "start rather than at the prompt. Spec 6.5.");
        }

        [UnityTest]
        public IEnumerator NoResponseWithinTheWindowProducesAnOmission()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.02f;   // 5000 ms timeout -> 100 ms

            TrialResult result = null;
            yield return _runner.Run(Plan(true), r => result = r);

            Assert.IsNotNull(result);
            Assert.AreEqual(TrialOutcome.Omission, result.Outcome);
            Assert.AreEqual(Answer.None, result.Answer);
            Assert.AreEqual(-1, result.ResponseTimeMs,
                "A trial with no answer must carry the -1 sentinel. Spec 6.6 relies on Omission " +
                "being classified before Anticipation precisely because -1 < 150.");
        }

        /// <summary>
        /// The other end of the same clock. A press made in the frame the response window opens is
        /// physically impossible as a decision - human simple RT does not go below ~150 ms - so it
        /// must land in spec 6.6's Anticipation bucket and leave the valid pool, however correct the
        /// answer happens to be.
        ///
        /// This was observed, not predicted: four tests in the first run of this file asserted Hit
        /// or CorrectRejection while pressing the instant the prompt opened, and the runner returned
        /// Anticipation for all four. The tests were wrong; the classification was right. This test
        /// is what stops that behaviour from being "fixed" away later.
        /// </summary>
        [UnityTest]
        public IEnumerator APressInTheSameInstantThePromptOpensIsAnAnticipation()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            PressDown(_refs.YesPress);   // no wait at all
            while (result == null) yield return null;

            Assert.AreEqual(Answer.Yes, result.Answer, "The press was not recorded at all.");
            Assert.AreEqual(TrialOutcome.Anticipation, result.Outcome,
                $"A press {result.ResponseTimeMs} ms after the prompt opened was classified as " +
                $"{result.Outcome}. Spec 6.6: below 150 ms the response is a guess, not a decision, " +
                "and it is excluded from d-prime whether or not the answer was correct.");
            Assert.IsFalse(result.CountsTowardValidPool);
        }

        // ------------------------------------------ A4: which edge of the gesture drives a response

        /// <summary>
        /// The response must be driven by PressOnsetTarget.Pressed (pointer-DOWN), never by
        /// Button.onClick. uGUI raises onClick from OnPointerClick - on pointer-UP, and only when
        /// the release lands back over the same target - so wiring onClick would fold the patient's
        /// press duration into every RT and would record a finger that slid off the target as an
        /// omission they never committed.
        ///
        /// This test presses and never releases. With the seam wired the answer lands; with onClick
        /// wired nothing arrives and the trial times out into an Omission.
        /// </summary>
        [UnityTest]
        public IEnumerator AResponseIsDrivenByPressOnsetAndNotByButtonOnClick()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            PressDown(_refs.YesPress);   // pointer-DOWN only: no release, no click

            while (result == null) yield return null;

            Assert.AreEqual(Answer.Yes, result.Answer,
                "A pointer-DOWN on the YES target did not register as a response. The runner is " +
                "listening to the wrong edge of the gesture - almost certainly Button.onClick, " +
                "which fires on pointer-UP and only if the release lands back on the target. That " +
                "folds press duration into every reaction time and turns a finger sliding off the " +
                "button into an omission the patient never committed.");
            Assert.AreEqual(TrialOutcome.Hit, result.Outcome);
            Assert.That(_refs.YesButton.onClick.GetPersistentEventCount(), Is.EqualTo(0),
                "The YES Button has a serialised onClick listener. The Button is here for its " +
                "colour tint only; its onClick is deliberately unsubscribed.");
        }

        [UnityTest]
        public IEnumerator ThePressOnsetSeamTellsYesApartFromNo()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            PressDown(_refs.NoPress);
            while (result == null) yield return null;

            Assert.AreEqual(Answer.No, result.Answer,
                "Pressing NO on a target trial did not record NO. Answer.Yes is default(Answer), " +
                "so a handler that cannot tell the targets apart fabricates a YES.");
            Assert.AreEqual(TrialOutcome.Miss, result.Outcome);
        }

        /// <summary>
        /// Rebinding must not leave two live handlers on the same seam. A doubled subscription
        /// would count one physical press twice, which is silent for the answer (the second is
        /// ignored) but corrupts the pre-prompt tap count.
        /// </summary>
        [UnityTest]
        public IEnumerator BindingTwiceDoesNotCountOnePressTwice()
        {
            BindTier(2);
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            PressDown(_refs.YesPress);   // during the probe, before the prompt

            while (!_runner.IsAwaitingResponse) yield return null;
            PressDown(_refs.NoPress);
            while (result == null) yield return null;

            Assert.AreEqual(1, result.PrePromptTapCount,
                "One physical press before the prompt was recorded " +
                $"{result.PrePromptTapCount} times. Bind() must detach the previous seams before " +
                "subscribing again.");
        }

        /// <summary>
        /// A press that arrives while no trial is running must not be carried into the next one.
        /// This is the "press from trial 7 lands in trial 8" failure the subscription lifetime has
        /// to prevent.
        /// </summary>
        [UnityTest]
        public IEnumerator APressBetweenTrialsDoesNotLandInTheNextTrialsResult()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.05f;

            TrialResult first = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => first = r));
            while (!_runner.IsAwaitingResponse) yield return null;
            PressDown(_refs.YesPress);
            while (first == null) yield return null;

            // Nothing is running now.
            PressDown(_refs.YesPress);
            PressDown(_refs.NoPress);
            yield return null;

            TrialResult second = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => second = r));
            while (!_runner.IsAwaitingResponse) yield return null;
            PressDown(_refs.NoPress);
            while (second == null) yield return null;

            Assert.AreEqual(Answer.Yes, first.Answer);
            Assert.AreEqual(Answer.No, second.Answer,
                "The second trial did not record its own answer.");
            Assert.AreEqual(0, second.PrePromptTapCount,
                "Presses made while no trial was in flight were attributed to the next trial.");
        }

        // --------------------------------------------------------- A6: pre-prompt taps are recorded

        [UnityTest]
        public IEnumerator AnswersAreIgnoredBeforeThePromptOpens()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            // Tap during the probe phase - must not become the response.
            _runner.SubmitAnswer(Answer.Yes);
            Assert.IsFalse(_runner.IsAwaitingResponse);

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.AreEqual(Answer.No, result.Answer,
                "The pre-prompt tap became the response. The patient cannot answer a prompt that " +
                "is not on screen.");
        }

        /// <summary>
        /// The same taps must not vanish. An impulsive tap during the reference, blank or probe is
        /// exactly what spec 6.6's Anticipation bucket exists to catch; discarded, it is invisible -
        /// the patient taps early, nothing happens, the prompt opens, they tap again, and the trial
        /// reports a clean normal reaction time.
        /// </summary>
        [UnityTest]
        public IEnumerator TapsBeforeThePromptAreCountedOnTheResultRatherThanDiscarded()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.2f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            _runner.SubmitAnswer(Answer.Yes);
            _runner.SubmitAnswer(Answer.No);
            yield return null;
            PressDown(_refs.YesPress);

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.AreEqual(3, result.PrePromptTapCount,
                $"Three taps landed before the prompt opened; the result carries " +
                $"{result.PrePromptTapCount}. A dropped observation cannot be recovered after the " +
                "session.");
            Assert.AreEqual(Answer.No, result.Answer);
            Assert.AreEqual(TrialOutcome.CorrectRejection, result.Outcome,
                "Recording the early taps must not change the classification - that is a clinical " +
                "decision, not an implementation one.");
        }

        [UnityTest]
        public IEnumerator ATrialAnsweredPromptlyCarriesNoPrePromptTaps()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.05f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            PressDown(_refs.YesPress);
            while (result == null) yield return null;

            Assert.AreEqual(0, result.PrePromptTapCount);
        }

        // --------------------------------------------------------------- spec 9.3: invalidation

        [UnityTest]
        public IEnumerator InvalidatingMidTrialEndsItAsInvalidated()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.InvalidateCurrentTrial();
            while (result == null) yield return null;

            Assert.AreEqual(TrialOutcome.Invalidated, result.Outcome);
        }

        /// <summary>
        /// A tab blur during the probe is the common case - the card was on screen and the patient
        /// was not looking at it. It must void the trial even though the response window had not
        /// opened yet.
        /// </summary>
        [UnityTest]
        public IEnumerator InvalidatingBeforeThePromptOpensStillVoidsTheTrial()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            _runner.InvalidateCurrentTrial();
            while (result == null) yield return null;

            Assert.AreEqual(TrialOutcome.Invalidated, result.Outcome,
                "A blur during the probe left the trial scoreable. Spec 9.3: the patient never saw " +
                "the card, so it must be excluded rather than recorded as a failure.");
        }

        [UnityTest]
        public IEnumerator InvalidationDoesNotLeakIntoTheFollowingTrial()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.05f;

            TrialResult first = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => first = r));
            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.InvalidateCurrentTrial();
            while (first == null) yield return null;

            TrialResult second = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => second = r));
            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            PressDown(_refs.YesPress);
            while (second == null) yield return null;

            Assert.AreEqual(TrialOutcome.Invalidated, first.Outcome);
            Assert.AreEqual(TrialOutcome.Hit, second.Outcome,
                "The invalidation flag survived into the next trial, voiding a trial the patient " +
                "did see.");
        }

        // ------------------------------------------------------------------- the prompt's surface

        [UnityTest]
        public IEnumerator ResponsePanelIsInteractableOnlyDuringThePrompt()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            // The rig's panel was left OPEN, exactly as the shipped scene saves it. Run()'s first
            // statements are synchronous, so by the time StartCoroutine returns it must be shut.
            Assert.IsFalse(_refs.ResponsePanel.interactable,
                "The response panel was still live after the trial started. It ships open, so " +
                "until Run() closes it a tap anywhere in the panel counts.");
            Assert.IsFalse(_refs.ResponsePanel.blocksRaycasts);

            while (!_runner.IsAwaitingResponse) yield return null;
            Assert.IsTrue(_refs.ResponsePanel.interactable);
            Assert.IsTrue(_refs.ResponsePanel.blocksRaycasts);

            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.IsFalse(_refs.ResponsePanel.interactable, "The panel must close after answering.");
            Assert.IsFalse(_refs.ResponsePanel.blocksRaycasts);
        }

        [UnityTest]
        public IEnumerator ResultCarriesTheOriginatingPlanAndATimestamp()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.05f;

            var plan = Plan(true);
            var before = System.DateTime.UtcNow;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(plan, r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.AreSame(plan, result.Plan);
            Assert.AreNotEqual(default(System.DateTime), result.OccurredAt);
            Assert.That(result.OccurredAt, Is.GreaterThanOrEqualTo(before),
                "OccurredAt predates the call that started the trial.");
            Assert.That(result.OccurredAt, Is.LessThan(System.DateTime.UtcNow),
                "OccurredAt is in the future.");
        }

        /// <summary>
        /// OccurredAt is stamped when the trial BEGINS, not when its response window closes, so
        /// trial timestamps are monotonic and evenly spaced regardless of how fast the patient
        /// answered. On Tier 1 the difference is up to 9.5 s.
        /// </summary>
        [UnityTest]
        public IEnumerator OccurredAtMarksTheStartOfTheTrialNotItsEnd()
        {
            BindTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            var atPrompt = System.DateTime.UtcNow;
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.That(result.OccurredAt, Is.LessThanOrEqualTo(atPrompt),
                "OccurredAt is later than the moment the prompt opened, so it is being stamped " +
                "somewhere after the trial began. A field called OccurredAt has to mean when the " +
                "trial happened.");
        }

        // ------------------------------------------------------------- A5: the RT scaler is gated

        /// <summary>
        /// The RT scaler multiplies every reaction time in a session and leaves the numbers looking
        /// plausible, so nothing downstream can detect it. It must not be public API on the
        /// shipping class.
        /// </summary>
        [Test]
        public void TheReactionTimeScalerIsNotPublicApi()
        {
            var asPublic = typeof(TrialRunner).GetProperty(
                "TimeScaleForTests", BindingFlags.Instance | BindingFlags.Public);

            Assert.IsNull(asPublic,
                "TrialRunner.TimeScaleForTests is public. A public setter silently multiplies " +
                "every reaction time in the session and no assertion downstream can notice, " +
                "because the numbers stay plausible. Keep it internal.");

            var asField = typeof(TrialRunner).GetField(
                "TimeScaleForTests", BindingFlags.Instance | BindingFlags.Public);
            Assert.IsNull(asField, "TimeScaleForTests is exposed as a public field.");
        }

        [Test]
        public void TheReactionTimeScalerRefusesAValueThatWouldCorruptRt()
        {
            BindTier(2);

            Assert.Throws<System.ArgumentOutOfRangeException>(() => _runner.TimeScaleForTests = 0f);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _runner.TimeScaleForTests = -1f);
            Assert.AreEqual(1f, _runner.TimeScaleForTests,
                "A rejected assignment still changed the scale.");
        }

        [Test]
        public void TheRunnerDefaultsToUnscaledRealTime()
        {
            Assert.AreEqual(1f, _runner.TimeScaleForTests,
                "A fresh runner does not report real time. Every RT would be scaled from the " +
                "first trial of the first session.");
        }

        // ---------------------------------------------------------------------------- misuse

        [Test]
        public void RunBeforeBindFailsLoudlyRatherThanNullReferencingMidTrial()
        {
            var go = new GameObject("Unbound");
            try
            {
                var unbound = go.AddComponent<TrialRunner>();
                var e = Assert.Throws<System.InvalidOperationException>(
                    () => unbound.Run(Plan(true), null).MoveNext());
                Assert.That(e.Message, Does.Contain("Bind"));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
