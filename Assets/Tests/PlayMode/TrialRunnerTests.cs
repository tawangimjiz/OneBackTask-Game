using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;
using TMPro;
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
            // The boot gate, mirrored. CardCatalog refuses to hand out a card until
            // TryValidate has passed (spec 9.3), so a rig that skipped it would be
            // testing a state production never reaches.
            Assert.IsTrue(_catalog.TryValidate(out var catalogError), catalogError);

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

            // Minimal feedback badge rig - see FeedbackMarkAndBadgeMatchTheOutcome. Not wired for
            // every test above; SetFeedback null-checks each of these, so their absence is not
            // what those tests exercise.
            var scoreGo = new GameObject("Score", typeof(TextMeshProUGUI));
            scoreGo.transform.SetParent(canvasGo.transform, false);
            _refs.ScoreText = scoreGo.GetComponent<TextMeshProUGUI>();

            var badgeGo = new GameObject("FeedbackIconBadge", typeof(Image));
            badgeGo.transform.SetParent(canvasGo.transform, false);
            _refs.FeedbackIconBadge = badgeGo.GetComponent<Image>();

            var feedbackTextGo = new GameObject("FeedbackText", typeof(TextMeshProUGUI));
            feedbackTextGo.transform.SetParent(canvasGo.transform, false);
            _refs.FeedbackText = feedbackTextGo.GetComponent<TextMeshProUGUI>();

            var feedbackIconGo = new GameObject("FeedbackIcon", typeof(TextMeshProUGUI));
            feedbackIconGo.transform.SetParent(badgeGo.transform, false);
            _refs.FeedbackIcon = feedbackIconGo.GetComponent<TextMeshProUGUI>();

            _refs.FeedbackCheckMark = new GameObject("CheckMark");
            _refs.FeedbackCheckMark.transform.SetParent(badgeGo.transform, false);
            _refs.FeedbackCheckMark.SetActive(false);

            _refs.FeedbackCrossMark = new GameObject("CrossMark");
            _refs.FeedbackCrossMark.transform.SetParent(badgeGo.transform, false);
            _refs.FeedbackCrossMark.SetActive(false);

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
        /// staying well inside the scaled response window (5000 ms on tiers 1-3, 10000 ms on legacy tiers 4-5).
        /// </summary>
        private static WaitForSecondsRealtime PastTheAnticipationThreshold() =>
            new WaitForSecondsRealtime(0.05f);

        /// <summary>
        /// Resumes an enumerator whose first MoveNext() has already been called by hand, honouring
        /// the yield instruction it is currently sitting on. Used where a test has to find out
        /// whether Run()'s synchronous prologue throws before deciding to let the coroutine run.
        /// </summary>
        private static IEnumerator DriveTheRestOf(IEnumerator alreadyStarted)
        {
            yield return alreadyStarted.Current;
            while (alreadyStarted.MoveNext()) yield return alreadyStarted.Current;
        }

        /// <summary>
        /// Presses from Update(), which is the only place a test can reproduce the press a patient
        /// can physically make in the frame after the prompt paints.
        ///
        /// EventSystem is a MonoBehaviour, so real input is dispatched during
        /// ScriptRunBehaviourUpdate - BEFORE any coroutine resumed from "yield return null" in the
        /// same frame. OpenPrompt() runs in the runner's frame-N continuation, i.e. after frame N's
        /// input has already been dispatched, so frame N+1's Update is the earliest moment a press
        /// can arrive - and it arrives before the runner's frame N+1 continuation, which is where
        /// the RT clock starts. Pressing from a test coroutine cannot demonstrate that ordering
        /// because it would depend on where the test's own continuation sits in the frame.
        /// </summary>
        private sealed class PressAsSoonAsThePromptHasPainted : MonoBehaviour
        {
            public TrialRunner Runner;
            public PressOnsetTarget Target;

            public int PressedOnFrame = -1;
            public int PromptPaintedOnFrame = -1;
            public bool RunnerWasAwaitingAtPress;
            public bool PanelWasLiveAtPress;
            public CanvasGroup Panel;

            private void Update()
            {
                if (PressedOnFrame >= 0) return;
                if (Runner == null || Runner.PromptOpenedFrameForTests < 0) return;

                PromptPaintedOnFrame = Runner.PromptOpenedFrameForTests;
                RunnerWasAwaitingAtPress = Runner.IsAwaitingResponse;
                PanelWasLiveAtPress = Panel != null && Panel.blocksRaycasts;
                PressedOnFrame = Time.frameCount;

                Target.OnPointerDown(new PointerEventData(EventSystem.current));
            }
        }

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

        /// <summary>
        /// Spec 8.8's three cues (mark, colour, sentence) at the exact instant "feedback" fires -
        /// sampled from OnPhaseChangedForTests rather than after the coroutine returns, since
        /// SetFeedback runs synchronously right before EnterPhase(PhaseFeedback) and TrialRunner
        /// does not keep that state around afterwards.
        /// </summary>
        [UnityTest]
        public IEnumerator FeedbackMarkAndBadgeMatchTheOutcome()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.05f;

            bool checkActiveAtFeedback = false;
            bool crossActiveAtFeedback = false;
            Color badgeColorAtFeedback = default;
            string glyphAtFeedback = null;

            _runner.OnPhaseChangedForTests = phase =>
            {
                if (phase != "feedback") return;
                checkActiveAtFeedback = _refs.FeedbackCheckMark.activeSelf;
                crossActiveAtFeedback = _refs.FeedbackCrossMark.activeSelf;
                badgeColorAtFeedback = _refs.FeedbackIconBadge.color;
                glyphAtFeedback = _refs.FeedbackIcon.text;
            };

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            _runner.SubmitAnswer(Answer.No); // non-target, correctly rejected
            while (result == null) yield return null;

            Assert.AreEqual(TrialOutcome.CorrectRejection, result.Outcome,
                "test setup assumption: a considered No on a non-target trial is a CorrectRejection.");
            Assert.IsTrue(checkActiveAtFeedback, "CorrectRejection must show the tick mark.");
            Assert.IsFalse(crossActiveAtFeedback, "CorrectRejection must not show the cross mark.");
            Assert.AreEqual(FeedbackPalette.Correct, badgeColorAtFeedback,
                "badge must carry the Correct colour alongside the tick - spec 8.8.");
            Assert.AreEqual(string.Empty, glyphAtFeedback,
                "the tick mark replaces FeedbackIcon's text glyph for Correct, not sits beside it.");
        }

        [UnityTest]
        public IEnumerator TierTwo_ShowsProbeOnlyWithNoReferencePhase()
        {
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
        /// Tier 1 spends 17000 ms presenting cards before the prompt opens. If the clock were
        /// started at the top of Run() instead of at the prompt, every Tier 1 RT would be about
        /// 17000 ms too large and every trial would look like a slow but valid response.
        ///
        /// The bound is deliberately loose. RT is real elapsed time divided by the scale, so at
        /// 0.1 a single frame of noise is reported as ten times its real length; a tight bound here
        /// would be a flaky test, not a stronger one.
        /// </summary>
        [UnityTest]
        public IEnumerator TheReactionTimeIsMeasuredFromThePromptNotFromTheTrialStart()
        {
            BindTier(1);
            _runner.TimeScaleForTests = 0.1f;   // 7500 + 2000 + 7500 ms of presentation -> 1700 ms

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return new WaitForSecondsRealtime(0.02f);
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.Greater(result.ResponseTimeMs, 0);
            Assert.Less(result.ResponseTimeMs, 2500,
                $"Reported RT was {result.ResponseTimeMs} ms for a press made ~20 ms (scaled: " +
                "~200 ms) after the prompt opened. Tier 1 presents cards for 17000 ms before the " +
                "prompt, so a value in that region means the clock is being started at the trial " +
                "start rather than at the prompt. Spec 6.5.");
        }

        [UnityTest]
        public IEnumerator NoResponseWithinTheWindowProducesAnOmission()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.02f;   // 10000 ms timeout -> 200 ms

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
        /// Medium (2) and Hard (3) are n=1 ReshowReference trials with a 5000 ms response window,
        /// not the legacy tiers' 10000 ms. Scale 0.1: window 500 ms real, legacy would be 1000 ms.
        /// Still awaiting at 0.9 * window; timed out as an Omission well before the legacy window.
        /// </summary>
        [UnityTest]
        public IEnumerator MediumTimesOutIntoAnOmissionAfterItsFiveSecondWindow() => TimesOutAfterFiveSeconds(2);

        [UnityTest]
        public IEnumerator HardTimesOutIntoAnOmissionAfterItsFiveSecondWindow() => TimesOutAfterFiveSeconds(3);

        private IEnumerator TimesOutAfterFiveSeconds(int tier)
        {
            BindTier(tier);
            const float scale = 0.1f;
            _runner.TimeScaleForTests = scale;
            Assert.AreEqual(5000, TierConfig.ForTier(tier).ResponseTimeoutMs);

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            float promptOpenedAt = Time.realtimeSinceStartup;

            yield return new WaitForSecondsRealtime(0.9f * 5000f / 1000f * scale);
            Assert.IsTrue(_runner.IsAwaitingResponse,
                $"Tier {tier} stopped awaiting before 90% of its 5000 ms window.");
            Assert.IsNull(result);

            while (_runner.IsAwaitingResponse) yield return null;
            float promptMs = (Time.realtimeSinceStartup - promptOpenedAt) * 1000f / scale;
            while (result == null) yield return null;

            Assert.AreEqual(TrialOutcome.Omission, result.Outcome);
            Assert.AreEqual(Answer.None, result.Answer);
            Assert.AreEqual(-1, result.ResponseTimeMs);
            Assert.Less(promptMs, 7500f,
                $"Tier {tier} prompt lasted ~{promptMs:F0} scaled ms - it is waiting on the legacy " +
                "10000 ms window rather than its own 5000 ms one.");
        }

        [UnityTest]
        public IEnumerator Medium_ShowsReferenceThenBlankThenProbeThenPrompt()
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

            CollectionAssert.AreEqual(
                new[] { "reference", "blank", "probe", "prompt", "feedback" }, observed);
        }

        /// <summary>
        /// ScreenRefs.SetFeedbackMark directly: tick/cross for scored outcomes, a text glyph on a
        /// neutral badge for non-scored ones, and null hides the badge and every mark - the
        /// Guided Tutorial relies on null to keep the empty badge circle off-screen.
        /// </summary>
        [Test]
        public void SetFeedbackMarkShowsTheRightMarkAndNullHidesEverything()
        {
            _refs.SetFeedbackMark(TrialOutcome.Hit);
            Assert.IsTrue(_refs.FeedbackIconBadge.enabled);
            Assert.AreEqual(FeedbackPalette.Correct, _refs.FeedbackIconBadge.color);
            Assert.IsTrue(_refs.FeedbackCheckMark.activeSelf);
            Assert.IsFalse(_refs.FeedbackCrossMark.activeSelf);
            Assert.AreEqual(string.Empty, _refs.FeedbackIcon.text);

            _refs.SetFeedbackMark(TrialOutcome.FalseAlarm);
            Assert.IsTrue(_refs.FeedbackIconBadge.enabled);
            Assert.AreEqual(FeedbackPalette.Wrong, _refs.FeedbackIconBadge.color);
            Assert.IsFalse(_refs.FeedbackCheckMark.activeSelf);
            Assert.IsTrue(_refs.FeedbackCrossMark.activeSelf);
            Assert.AreEqual(string.Empty, _refs.FeedbackIcon.text);

            _refs.SetFeedbackMark(TrialOutcome.Omission);
            Assert.IsTrue(_refs.FeedbackIconBadge.enabled);
            Assert.AreEqual(FeedbackPalette.Neutral, _refs.FeedbackIconBadge.color);
            Assert.IsFalse(_refs.FeedbackCheckMark.activeSelf);
            Assert.IsFalse(_refs.FeedbackCrossMark.activeSelf);
            Assert.AreEqual(Strings.IconFor(TrialOutcome.Omission), _refs.FeedbackIcon.text);

            _refs.SetFeedbackMark(null);
            Assert.IsFalse(_refs.FeedbackIconBadge.enabled, "null must hide the empty badge circle.");
            Assert.IsFalse(_refs.FeedbackCheckMark.activeSelf);
            Assert.IsFalse(_refs.FeedbackCrossMark.activeSelf);
            Assert.AreEqual(string.Empty, _refs.FeedbackIcon.text);
        }

        /// <summary>
        /// unlimitedResponseTime is for practice trials, which get no response deadline so the
        /// patient can learn the mechanics without feeling rushed - see SessionController.RunBlock,
        /// which passes practice's own flag through as this parameter. Same scenario as
        /// NoResponseWithinTheWindowProducesAnOmission (nothing pressed, well past the scaled
        /// timeout) but with the flag set: this must NOT time out into an Omission, and a press
        /// after that point must still land as the response, still with a real, accurately-measured
        /// reaction time - the flag removes only the deadline, not the measurement.
        /// </summary>
        [UnityTest]
        public IEnumerator UnlimitedResponseTimeNeverTimesOutIntoAnOmissionAndStillRecordsThePress()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.02f;   // 10000 ms timeout -> 200 ms, if it still applied

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r, unlimitedResponseTime: true));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return new WaitForSecondsRealtime(0.3f); // well past the scaled 200 ms timeout

            Assert.IsNull(result, "a trial with unlimitedResponseTime must not time out on its own");
            Assert.IsTrue(_runner.IsAwaitingResponse, "the response window must still be open");

            yield return PastTheAnticipationThreshold();
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.AreEqual(Answer.Yes, result.Answer, "the late press must still be recorded");
            Assert.AreNotEqual(TrialOutcome.Omission, result.Outcome);
            Assert.Greater(result.ResponseTimeMs, 0,
                "a real reaction time must still be measured - the flag removes the deadline, not " +
                "the clock.");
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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
            BindTier(4);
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

            // Three assertions rather than one, in this order, because the single Outcome
            // assertion this replaced named the wrong defect when it failed. Under an onClick
            // mutation the press never arrived at all, the trial timed out into an Omission, and
            // the message told the reader "the invalidation flag survived into the next trial" -
            // sending them to look at a flag that was working correctly.
            Assert.AreEqual(Answer.Yes, second.Answer,
                $"The second trial recorded {second.Answer}, so no response arrived at all and this " +
                "test cannot say anything about invalidation leaking. Look at the response path " +
                "first - the press-onset wiring, or the response window - not at the invalidation " +
                "flag.");
            Assert.IsFalse(second.Invalidated,
                "The invalidation flag survived into the next trial, voiding a trial the patient " +
                "did see. The flag has to be cleared in Run()'s prologue.");
            Assert.AreEqual(TrialOutcome.Hit, second.Outcome,
                "The second trial recorded a YES and was not invalidated, yet it is not a Hit, so " +
                "something else about the classification is wrong.");
        }

        // ------------------------------------------------------------------- the prompt's surface

        [UnityTest]
        public IEnumerator ResponsePanelIsInteractableOnlyDuringThePrompt()
        {
            BindTier(4);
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
            BindTier(4);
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
        /// answered. On the reshow tiers the difference is up to 17 s (Easy).
        /// </summary>
        [UnityTest]
        public IEnumerator OccurredAtMarksTheStartOfTheTrialNotItsEnd()
        {
            BindTier(4);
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
            BindTier(4);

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

        // --------------------------------------- F1: one trial at a time, or one press becomes two

        /// <summary>
        /// Two concurrent Run() coroutines on one runner share _submitted and _rtClock, so a single
        /// physical press is read by both and becomes TWO TrialResults with identical reaction
        /// times - a Hit on one plan and a False Alarm on the other. Both count toward the valid
        /// pool, so both feed d-prime, from one finger movement. That is fabricated clinical data.
        ///
        /// The second Run() must therefore refuse. It has to THROW rather than return quietly: a
        /// silent no-op would leave SessionController believing a trial ran. Task 13 is where this
        /// gets triggered - a resume path, a retry, a double-advance - so the guard has to exist
        /// before that code is written.
        ///
        /// The test lets the defect express itself if the guard is absent: it drives the second
        /// coroutine to completion and counts the results one press produced.
        /// </summary>
        [UnityTest]
        public IEnumerator ASecondConcurrentRunIsRefusedRatherThanTurningOnePressIntoTwoResults()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.1f;

            var results = new List<TrialResult>();

            _runner.StartCoroutine(_runner.Run(Plan(true), r => results.Add(r)));

            // Run()'s guards live in its synchronous prologue, so MoveNext() is what runs them.
            IEnumerator second = _runner.Run(Plan(false), r => results.Add(r));
            System.InvalidOperationException refused = null;
            try
            {
                second.MoveNext();
            }
            catch (System.InvalidOperationException e)
            {
                refused = e;
            }

            if (refused == null) _runner.StartCoroutine(DriveTheRestOf(second));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();

            PressDown(_refs.YesPress);   // ONE press by the patient

            while (results.Count == 0) yield return null;
            yield return new WaitForSecondsRealtime(1f);   // time for a second trial to land too

            Assert.AreEqual(1, results.Count,
                $"One press produced {results.Count} TrialResults: " +
                string.Join(", ", results.ConvertAll(r => $"{r.Answer}/{r.Outcome}/rt={r.ResponseTimeMs}")) +
                ". Two concurrent Run() calls share this runner's _submitted and _rtClock, so one " +
                "finger movement is recorded as two responses - and both of them count toward " +
                "d-prime. Run() must refuse to start while a trial is in flight.");

            Assert.IsNotNull(refused,
                "The second Run() did not throw. Returning quietly is not good enough: " +
                "SessionController would go on believing that trial ran and would wait for a result " +
                "that never arrives.");
            Assert.That(refused.Message, Does.Contain("in flight"));

            Assert.AreEqual(TrialOutcome.Hit, results[0].Outcome,
                "The refused second Run() disturbed the trial that was legitimately running.");
        }

        [UnityTest]
        public IEnumerator TheRunnerAcceptsAnotherTrialOnceTheFirstHasHandedBack()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.05f;

            TrialResult first = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => first = r));
            while (first == null) yield return null;

            Assert.IsFalse(_runner.IsTrialInFlight,
                "The runner still reports a trial in flight after handing its result back, so " +
                "every following Run() would be refused. The in-flight guard must not brick the " +
                "runner it protects.");

            TrialResult second = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => second = r));
            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            PressDown(_refs.NoPress);
            while (second == null) yield return null;

            Assert.AreEqual(TrialOutcome.CorrectRejection, second.Outcome);
        }

        // ------------------------------- F2: the reported RT IS the elapsed captured at the press

        /// <summary>
        /// Reading the clock where the polling loop notices the flag instead of at the press adds
        /// up to one frame of polling latency to every reaction time in the session. That is ~0.4 ms
        /// under -batchmode and ~16.7 ms at 60 Hz in a browser, which is exactly why this guard is
        /// STRUCTURAL and carries no tolerance: the effect is 40x too small to be seen headless, so
        /// no assertion about the SIZE of a reaction time made in this environment could ever catch
        /// the regression. A reviewer reverted the read to the loop's own clock read and all 28
        /// tests in this file stayed green.
        ///
        /// What is asserted instead is provenance: the number divided to produce
        /// TrialResult.ResponseTimeMs must be the same number SubmitAnswer captured at the press,
        /// exactly, and the reported integer must be that number scaled - computed here with the
        /// runner's own scale so the arithmetic cannot drift. A fresh clock read taken after the
        /// loop is a different double, on any platform, at any frame rate.
        /// </summary>
        [UnityTest]
        public IEnumerator TheReportedReactionTimeIsTheElapsedCapturedAtThePressNotAFreshClockRead()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();

            PressDown(_refs.YesPress);

            // Read in the press's own frame: nothing else writes this field until the next Run().
            double elapsedAtPress = _runner.SubmittedElapsedMsForTests;
            Assert.Greater(elapsedAtPress, 0d,
                "SubmitAnswer recorded no elapsed time for the press, so the rest of this test " +
                "cannot say anything about where the reaction time came from.");

            while (result == null) yield return null;

            Assert.That(_runner.ElapsedUsedForTheResultMsForTests, Is.EqualTo(elapsedAtPress),
                $"The value divided to produce ResponseTimeMs was " +
                $"{_runner.ElapsedUsedForTheResultMsForTests} ms, but the press was captured at " +
                $"{elapsedAtPress} ms. Those must be the SAME reading. A fresh " +
                "_rtClock.Elapsed read taken where the polling loop exits adds up to a frame of " +
                "polling latency to every reaction time in the session - ~0.4 ms here, ~16.7 ms in " +
                "a 60 Hz browser, which is where patients are actually measured. Spec 6.5.");

            Assert.AreEqual(
                (int)System.Math.Round(elapsedAtPress / _runner.TimeScaleForTests),
                result.ResponseTimeMs,
                $"ResponseTimeMs is {result.ResponseTimeMs} ms; the elapsed captured at the press, " +
                $"scaled, is {(int)System.Math.Round(elapsedAtPress / _runner.TimeScaleForTests)} ms. " +
                "The reaction time that reaches TrialResult must be the one measured at the press.");
        }

        // ------------------------- F3: no press onto a live panel is reclassified as no response

        /// <summary>
        /// The one-frame dead zone. OpenPrompt() makes the response panel raycast-live in frame N,
        /// but the RT clock - and the old IsAwaitingResponse gate - only opened in frame N+1. Real
        /// input is dispatched from EventSystem.Update, before coroutine continuations, so frame N+1
        /// is the earliest frame a press can arrive and the gate was still shut when it did.
        ///
        /// Three things followed, in order of how much they matter. Spec 6.6 was violated: a press
        /// that fast is an Anticipation, but instead it was not a response at all - the window
        /// stayed open, the patient answered again, and the trial reported the SECOND tap as a clean
        /// reaction time, which is impulsivity made invisible. The patient was also told their tap
        /// landed when it did not, because the Button gives its pressed-colour tint for a press the
        /// runner refuses. And the minimum recordable RT was one frame, so the Anticipation bucket
        /// could not capture the fastest presses at all.
        ///
        /// ROUTE TAKEN: the gate is _pressWindow, which opens in the same synchronous block that
        /// makes the panel raycast-live, so there is no frame in which one is true and the other is
        /// not. A press that beats the clock is recorded as elapsed 0, which Classify buckets as an
        /// Anticipation because 0 &lt; 150. The alternative - making the panel live only when the
        /// clock starts - would have moved the dead zone rather than closed it: the prompt would then
        /// paint a frame before it could be answered, and the patient would be looking at a live-
        /// looking prompt that ignores them.
        ///
        /// Presses made BEFORE the prompt paints are a different population and their behaviour is
        /// unchanged - see AnswersAreIgnoredBeforeThePromptOpens and
        /// TapsBeforeThePromptAreCountedOnTheResultRatherThanDiscarded.
        /// </summary>
        [UnityTest]
        public IEnumerator APressInTheFrameAfterThePromptPaintsIsAResponseNotANonResponse()
        {
            BindTier(1);   // Tier 1: the prompt is 17000 scaled ms (Easy) in, so Update has time to arm
            _runner.TimeScaleForTests = 0.1f;

            var presserGo = new GameObject("PressesFromUpdate");
            var presser = presserGo.AddComponent<PressAsSoonAsThePromptHasPainted>();
            presser.Runner = _runner;
            presser.Target = _refs.YesPress;
            presser.Panel = _refs.ResponsePanel;

            try
            {
                TrialResult result = null;
                _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

                while (result == null) yield return null;

                Assert.GreaterOrEqual(presser.PressedOnFrame, 0, "the presser never fired.");
                Assert.AreEqual(presser.PromptPaintedOnFrame + 1, presser.PressedOnFrame,
                    "the press did not land in the frame after the prompt painted, so this test is " +
                    "not exercising the dead zone it exists for.");
                Assert.IsTrue(presser.PanelWasLiveAtPress,
                    "the response panel was not raycast-live at the press, so the patient could not " +
                    "have hit it and this test is not exercising the dead zone.");
                Assert.IsFalse(presser.RunnerWasAwaitingAtPress,
                    "the RT clock had already started at the press, so this test is not exercising " +
                    "the dead zone - it must press before the runner's frame N+1 continuation.");

                Assert.AreEqual(Answer.Yes, result.Answer,
                    $"A press on the live YES panel one frame after the prompt painted was recorded " +
                    $"as {result.Answer}/{result.Outcome}, i.e. as no response at all. The panel was " +
                    "raycast-live and the Button gave its pressed tint, so the patient was told the " +
                    "tap landed. The response window then stays open, the patient taps again, and " +
                    "the trial reports the SECOND tap as a clean reaction time - which is the " +
                    "impulsivity spec 6.6's Anticipation bucket exists to catch, made invisible.");

                Assert.AreEqual(TrialOutcome.Anticipation, result.Outcome,
                    $"rt={result.ResponseTimeMs}. A press one frame after the prompt paints is far " +
                    "under the 150 ms threshold, so spec 6.6 puts it in the Anticipation bucket and " +
                    "out of the valid pool - not in Hit, and not in Omission.");

                Assert.IsFalse(result.CountsTowardValidPool);
                Assert.AreEqual(0, result.ResponseTimeMs,
                    "A press that beat the clock's first frame must report 0, not the previous " +
                    "trial's leftover Stopwatch reading.");
                Assert.AreEqual(0, result.PrePromptTapCount,
                    "The press landed AFTER the prompt painted, so it is the response, not a " +
                    "pre-prompt tap. Counting it as one would be the old bug wearing a new label.");
            }
            finally
            {
                Object.DestroyImmediate(presserGo);
            }
        }

        // ------------------- F4: an abandoned Run() must not leave the response window armed

        /// <summary>
        /// A StopCoroutine on tab-close, or any exception thrown mid-coroutine, used to leave
        /// IsAwaitingResponse true, the response panel raycast-live and the RT clock running
        /// indefinitely, with no result ever built and onComplete never fired. Run()'s try/finally
        /// is what closes the window and stops the clock on every exit path.
        ///
        /// This matters more now than it did before: the in-flight guard refuses a second Run(), so
        /// a trial that never clears _trialInFlight would brick the runner for the rest of the
        /// session.
        /// </summary>
        [UnityTest]
        public IEnumerator AbandoningATrialClosesTheResponseWindowInsteadOfLeavingItArmed()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult dropped = null;
            IEnumerator running = _runner.Run(Plan(true), r => dropped = r);
            _runner.StartCoroutine(running);

            while (!_runner.IsAwaitingResponse) yield return null;

            _runner.StopCoroutine(running);

            // Up to two frames, not one, and the reason is worth knowing rather than tuning away.
            // Run()'s try/finally does NOT close the window here: Unity's StopCoroutine stops
            // iterating the enumerator without disposing it, so the finally block never runs. What
            // closes it is the Update() watchdog, which needs the polling loop's heartbeat to go two
            // frames stale before it can distinguish "abandoned" from "healthy and one frame behind".
            // A caller that knows it is abandoning a trial should call AbortTrial() instead and pay
            // no latency at all - see TheExplicitAbortClosesTheWindowWithoutWaitingForTheWatchdog.
            for (int i = 0; i < 4 && _runner.IsAwaitingResponse; i++) yield return null;

            Assert.IsFalse(_runner.IsAwaitingResponse,
                "The response window is still open on a trial that was abandoned mid-flight. " +
                "try/finally cannot close it - StopCoroutine does not dispose the iterator - so the " +
                "Update() watchdog is what has to, and it is not firing.");
            Assert.IsFalse(_refs.ResponsePanel.blocksRaycasts,
                "The response panel is still raycast-live after the trial was abandoned, so a tap " +
                "anywhere in it still hits a Button and still tints.");
            Assert.IsFalse(_refs.ResponsePanel.interactable);
            Assert.IsFalse(_runner.IsTrialInFlight,
                "The runner still believes a trial is in flight, so the in-flight guard will refuse " +
                "every following Run() and the session cannot continue.");
            Assert.IsNull(dropped, "An abandoned trial must not hand back a result.");

            // ... and the runner is usable for the next trial, with no state carried over.
            TrialResult next = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => next = r));
            while (!_runner.IsAwaitingResponse) yield return null;
            yield return PastTheAnticipationThreshold();
            PressDown(_refs.NoPress);
            while (next == null) yield return null;

            Assert.AreEqual(TrialOutcome.CorrectRejection, next.Outcome);
            Assert.AreEqual(0, next.PrePromptTapCount,
                "State from the abandoned trial leaked into the next one.");
        }

        /// <summary>
        /// The watchdog costs up to two frames, during which the response panel is still raycast-live
        /// and a patient's tap still tints a Button that will not record it. AbortTrial() is the path
        /// for a caller that KNOWS it is abandoning the trial - Task 13's visibility handling - and it
        /// has to close the window in the same frame, with no watchdog latency at all.
        ///
        /// Asserted with no intervening yield precisely so it fails if AbortTrial ever starts
        /// deferring the work to Update().
        /// </summary>
        [UnityTest]
        public IEnumerator TheExplicitAbortClosesTheWindowWithoutWaitingForTheWatchdog()
        {
            BindTier(4);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult dropped = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => dropped = r));
            while (!_runner.IsAwaitingResponse) yield return null;

            _runner.AbortTrial();

            Assert.IsFalse(_runner.IsAwaitingResponse,
                "AbortTrial() did not close the response window in the calling frame.");
            Assert.IsFalse(_refs.ResponsePanel.blocksRaycasts,
                "AbortTrial() left the response panel raycast-live, so a tap still hits a Button.");
            Assert.IsFalse(_runner.IsTrialInFlight,
                "AbortTrial() left the in-flight flag set, which bricks every following Run().");
            Assert.IsNull(dropped,
                "AbortTrial() handed back a result. An abandoned trial must not enter the scored " +
                "pool - the patient did not complete it.");

            // Calling it with nothing running must be a no-op rather than a throw: a visibility
            // handler cannot know whether a trial happens to be in flight when the tab blurs.
            Assert.DoesNotThrow(() => _runner.AbortTrial());
        }

        // ---------------------------------------------------------------------------- misuse

        // ------------------ F5/F6: a Bind that cannot show a card, or cannot receive an answer

        /// <summary>
        /// A null press seam is silent and fatal to the measurement: Bind used to succeed, NO would
        /// work, and YES would simply be unreachable - so every target trial in the session becomes
        /// a Miss or an Omission, the hit rate collapses and d-prime is destroyed, with no exception,
        /// no log line and a green suite. Run() already throws loudly for a missing config.
        /// </summary>
        [Test]
        public void BindRefusesAScreenRefsThatLeavesAnAnswerUnreachable()
        {
            Object.DestroyImmediate(_refs.YesPress);

            var e = Assert.Throws<System.InvalidOperationException>(() => BindTier(4),
                "Bind() accepted a ScreenRefs with no YES press seam. The patient could then never " +
                "answer YES: every target trial would become a Miss or an Omission and d-prime " +
                "would be measuring the wiring rather than the patient - silently.");
            Assert.That(e.Message, Does.Contain("YesPress"));
        }

        [Test]
        public void BindRefusesAScreenRefsWithNoCardToShow()
        {
            _refs.CardImage = null;

            var e = Assert.Throws<System.InvalidOperationException>(() => BindTier(4),
                "Bind() accepted a ScreenRefs with no card Image. Every phase would run to time " +
                "with nothing on screen and the patient would be answering about a card they were " +
                "never shown.");
            Assert.That(e.Message, Does.Contain("CardImage"));
        }

        [Test]
        public void BindRefusesNullArguments()
        {
            Assert.Throws<System.ArgumentNullException>(
                () => _runner.Bind(null, TierConfig.ForTier(4), _cardView));
            Assert.Throws<System.ArgumentNullException>(
                () => _runner.Bind(_refs, null, _cardView));
            Assert.Throws<System.ArgumentNullException>(
                () => _runner.Bind(_refs, TierConfig.ForTier(4), null));
        }

        /// <summary>
        /// CardView's observable state must describe the screen, not the intent.
        ///
        /// It used to assign CurrentCardIndex before the "if the Image and catalogue are both there"
        /// guard, so ShowCard(3) reported "showing card 3, not the back" while the Image was still
        /// displaying card_back - or nothing. 27 of the 28 tests in this file observe those two
        /// properties rather than the Image itself, so a null ScreenRefs.CardImage would have left
        /// every phase test green while the patient saw no cards at all. That is the shape of the
        /// Task 11 blocker, where 216 passing tests coexisted with a scene that could not process a
        /// tap.
        /// </summary>
        [Test]
        public void CardViewNeverClaimsToShowSomethingTheImageIsNotShowing()
        {
            _cardView.ShowCard(3);
            Assert.AreEqual(3, _cardView.CurrentCardIndex);
            Assert.IsFalse(_cardView.IsShowingBack);
            Assert.AreSame(_catalog.GetCard(3), _refs.CardImage.sprite,
                "CurrentCardIndex says card 3 but the Image is showing something else.");

            // A bad index throws inside GetCard. The observable state must not have moved.
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _cardView.ShowCard(999));
            Assert.AreEqual(3, _cardView.CurrentCardIndex,
                "A ShowCard() that threw still moved CurrentCardIndex, so the property now points " +
                "at a card that was never displayed.");
            Assert.AreSame(_catalog.GetCard(3), _refs.CardImage.sprite);

            // The Image going away must not leave the properties describing a screen that is gone.
            Object.DestroyImmediate(_refs.CardImage);
            Assert.IsNull(_cardView.CurrentCardIndex,
                "The card Image is destroyed and CurrentCardIndex still names a card.");
            Assert.IsFalse(_cardView.IsShowingBack,
                "The card Image is destroyed, so nothing is on screen - not even the back.");
        }

        [Test]
        public void CardViewRefusesToBindWithoutAnImageOrACatalogue()
        {
            var go = new GameObject("UnboundCardView");
            try
            {
                var view = go.AddComponent<CardView>();

                Assert.Throws<System.ArgumentNullException>(() => view.Bind(null, _catalog),
                    "CardView.Bind() accepted a null Image. Every phase then runs to time with " +
                    "nothing on screen while the observable state reports cards.");
                Assert.Throws<System.ArgumentNullException>(() => view.Bind(_refs.CardImage, null));

                Assert.IsNull(view.CurrentCardIndex);
                Assert.IsFalse(view.IsShowingBack,
                    "An unbound CardView reports that it is showing the card back. It is showing " +
                    "nothing at all - there is no Image.");
                Assert.Throws<System.InvalidOperationException>(() => view.ShowCard(3));
                Assert.Throws<System.InvalidOperationException>(() => view.ShowBack());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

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
