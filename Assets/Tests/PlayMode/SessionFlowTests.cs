using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;
using OneBack.Telemetry;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OneBack.Tests
{
    /// <summary>
    /// The instrument, running, end to end. Everything below drives the SHIPPED scene rather than a
    /// rig, because the defect class this file exists to catch is "every part passes its own test and
    /// the assembled thing does not work" - which this project has already shipped twice.
    ///
    /// TIMING. Every test runs at <see cref="Scale"/>, which scales every phase duration and divides
    /// back out of the reported reaction time. A press must still clear spec 6.6's 150 ms
    /// anticipation floor in REPORTED milliseconds, so responses wait
    /// <see cref="PastTheAnticipationThreshold"/> of real time first - 50 ms real reports as 1000 ms
    /// at this scale, comfortably inside the scaled 250 ms response window. A test that pressed the
    /// instant IsAwaitingResponse went true would record 24 anticipations and assert nothing about
    /// signal detection.
    /// </summary>
    public sealed class SessionFlowTests
    {
        /// <summary>20x faster. Same value TrialRunnerTests uses for its outcome assertions.</summary>
        private const float Scale = 0.05f;

        private const string ValidQuery = "?patient_id=test-patient&tier=4";

        private SessionController _controller;
        private ScreenRefs _refs;
        private StubSink _sink;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // BEFORE the load, because by the time an instance exists its Start has already been
            // queued. The shipped scene now starts its own session (that is the whole of B1), and
            // every test below needs to install a sink, a time scale and a query string first -
            // none of which can be done to a session that is already running. The one test that
            // proves the auto-start exists turns this back off and reloads.
            SessionController.SuppressAutoStartForTests = true;

            // Loaded by name through the runtime SceneManager, not EditorSceneManager: referencing
            // UnityEditor here would force this whole assembly to be Editor-only and it could no
            // longer run as a PlayMode suite. BuildMainGameScene registers MainGame as build scene 0,
            // which is what makes this name resolve.
            yield return SceneManager.LoadSceneAsync("MainGame", LoadSceneMode.Single);

            _controller = UnityEngine.Object.FindFirstObjectByType<SessionController>();
            Assert.IsNotNull(_controller, "MainGame.unity must contain a SessionController.");

            _refs = UnityEngine.Object.FindAnyObjectByType<ScreenRefs>(FindObjectsInactive.Include);
            Assert.IsNotNull(_refs, "MainGame.unity must contain a ScreenRefs.");

            _sink = new StubSink();
            _controller.Sink = _sink;
            _controller.TimeScaleForTests = Scale;
            _controller.QueryOverrideForTests = ValidQuery;
        }

        [TearDown]
        public void RestoreTheAutoStart()
        {
            // Left ARMED between fixtures, which is the production default. A stale suppression
            // would silently disarm the thing B1 exists to guarantee.
            SessionController.SuppressAutoStartForTests = false;

            // Unconditional, not a try/finally in the one test that flips this: a `yield return
            // someEnumerator` that throws deep inside the child is driven by Unity's own coroutine
            // engine, not by a nested call within this method's state machine, so an exception
            // there does NOT unwind through a try/finally wrapped around that yield - it skips the
            // finally entirely and leaves the flag stuck false, hanging every test that runs after
            // it. A [TearDown] runs regardless of how the test coroutine ended, so it is the only
            // place this reset is actually reliable.
            SessionController.SkipGuidedTutorialForTests = true;
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// A real click, through the Button, not through the method it calls.
        ///
        /// ExecuteEvents.Execute reaches Button.OnPointerClick, which refuses the press unless the
        /// button is ACTIVE and INTERACTABLE - so a button sitting on a hidden screen, or on a
        /// screen this phase does not show, fails here rather than passing on a direct call.
        /// </summary>
        private static void Click(Button button)
        {
            Assert.IsTrue(button != null, "there is no button to click");
            Assert.IsTrue(button.isActiveAndEnabled,
                $"{button.name} is not active, so no pointer event can reach it");

            ExecuteEvents.Execute(button.gameObject,
                new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        }

        private static WaitForSecondsRealtime PastTheAnticipationThreshold() =>
            new WaitForSecondsRealtime(0.05f);

        /// <summary>
        /// Releases whichever gate is currently open. Paused is included deliberately: spec 9.3's
        /// "pause, resume from the next trial" means a blur produces a gate the patient must clear,
        /// and a helper that did not know about it would hang instead of failing usefully.
        /// </summary>
        private void ReleaseGateIfOpen()
        {
            var phase = _controller.CurrentPhase;
            if (phase == SessionController.Phase.Instructions ||
                phase == SessionController.Phase.Ready ||
                phase == SessionController.Phase.Paused)
            {
                _controller.AdvanceFromGateForTests();
            }
        }

        /// <summary>
        /// Taps Dobby's advance button whenever he is actually waiting for one. Needed since
        /// PracticeNarrator.ShowFeedback became advance-on-tap: without this, a helper that only
        /// ever answers trial prompts would hang forever on the practice block's feedback beat,
        /// which no longer closes on its own.
        /// </summary>
        private void AdvanceDobbyIfWaiting()
        {
            if (_refs.DialogueAdvanceIndicator != null && _refs.DialogueAdvanceIndicator.activeSelf)
                Click(_refs.DialogueAdvanceButton);
        }

        /// <summary>Answers every prompt until the controller reaches Summary or Error.</summary>
        private IEnumerator PlayThrough(Answer answer, float timeoutSeconds = 120f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (_controller.CurrentPhase != SessionController.Phase.Summary &&
                   _controller.CurrentPhase != SessionController.Phase.Error)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"stuck in {_controller.CurrentPhase} after {timeoutSeconds}s");

                ReleaseGateIfOpen();
                AdvanceDobbyIfWaiting();

                if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                {
                    yield return PastTheAnticipationThreshold();
                    if (_controller.Runner.IsAwaitingResponse)
                        _controller.Runner.SubmitAnswer(answer);
                }

                yield return null;
            }
        }

        private IEnumerator WaitUntil(Func<bool> condition, string what, float timeoutSeconds = 60f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"timed out waiting for {what}; phase={_controller.CurrentPhase}");
                yield return null;
            }
        }

        /// <summary>Plays until the scored block is under way, answering everything with No.</summary>
        private IEnumerator PlayIntoTheScoredBlock()
        {
            float deadline = Time.realtimeSinceStartup + 90f;
            while (_controller.CurrentPhase != SessionController.Phase.Scored)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"never reached Scored; stuck in {_controller.CurrentPhase}");

                ReleaseGateIfOpen();
                AdvanceDobbyIfWaiting();

                if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                {
                    yield return PastTheAnticipationThreshold();
                    if (_controller.Runner.IsAwaitingResponse)
                        _controller.Runner.SubmitAnswer(Answer.No);
                }

                yield return null;
            }
        }

        private sealed class MemoryStore : IPersistentStore
        {
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>();

            public string GetString(string key, string fallback) =>
                _values.TryGetValue(key, out var v) ? v : fallback;

            public void SetString(string key, string value) => _values[key] = value;
            public void DeleteKey(string key) => _values.Remove(key);
            public void Save() { }
        }

        // ---------------------------------------------------------------- spec 8.1 / 8.4: the flow

        [UnityTest]
        public IEnumerator AFullSessionReachesTheSummaryScreen()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.AreEqual(SessionController.Phase.Summary, _controller.CurrentPhase);
            Assert.IsTrue(_refs.SummaryScreen.activeSelf, "the summary screen is not the one showing");
        }

        /// <summary>
        /// A tier button goes straight into the scored block (structure.md's tier-selection
        /// decision + "no Guided Tutorial/Practice on the main path" change) - no practice trials
        /// at all unless the patient separately replays the "how to play" demo.
        /// </summary>
        [UnityTest]
        public IEnumerator AFullSessionRunsTwentyScoredTrialsAndNoPractice()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.AreEqual(0, _controller.AllTrials.Count(t => t.Plan.IsPractice));
            Assert.AreEqual(20, _controller.AllTrials.Count(t => !t.Plan.IsPractice));
        }

        [UnityTest]
        public IEnumerator PracticeTrialsNeverReachTheClinicalScore()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_controller.Config, scored);

            // Answering No to everything: 6 targets missed, 14 non-targets correctly rejected.
            Assert.AreEqual(0, clinical.Hits);
            Assert.AreEqual(6, clinical.Misses);
            Assert.AreEqual(14, clinical.CorrectRejections);
            Assert.AreEqual(20, clinical.ValidTrials);
        }

        [UnityTest]
        public IEnumerator AlwaysAnsweringNoIsCaughtByCriterionDespiteSeventyPercentAccuracy()
        {
            // This is the failure mode the original random-card spec could not detect.
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_controller.Config, scored);

            Assert.AreEqual(70.0, clinical.AccuracyPercent, 0.01, "accuracy alone looks passable");
            Assert.Less(clinical.DPrime, 0.5, "but d-prime shows no sensitivity");
            Assert.Greater(clinical.CriterionC, 0.5, "and criterion exposes the No bias");
        }

        [UnityTest]
        public IEnumerator TelemetryIsSentOnceAtSessionEndLabelledCompleted()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);
            yield return new WaitForSecondsRealtime(0.5f);

            Assert.IsNotNull(_sink.LastJson, "a payload must have been sent");
            StringAssert.Contains("\"game_code\": \"ONE_BACK_TASK\"", _sink.LastJson);
            StringAssert.Contains("\"session_status\": \"completed\"", _sink.LastJson);
        }

        [UnityTest]
        public IEnumerator MissingPatientIdShowsTheErrorScreenAndRunsNoTrials()
        {
            // Spec 9.3 refuses a session with no identity, and says so at error severity on
            // purpose. Expected here rather than silenced, so the message staying is part of the
            // contract: a refusal nobody can see in the console is a refusal nobody can diagnose.
            LogAssert.Expect(LogType.Error, new Regex("Session refused to start"));

            _controller.QueryOverrideForTests = "?tier=2";
            _controller.BeginSession();

            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Error,
                                   "the error screen", 10f);

            Assert.AreEqual(0, _controller.AllTrials.Count);
            Assert.IsTrue(_refs.ErrorScreen.activeSelf);
            Assert.AreEqual(Strings.ErrorMissingPatient, _refs.ErrorText.text);
        }

        // ------------------------------------------------------- fix round 1 B1: the scene runs

        /// <summary>
        /// THE test this file did not have. Nothing in the project called BeginSession outside a
        /// test: all 18 call sites were in this file, SessionController had no Start and no
        /// OnEnable, and BuildMainGameScene created the component and stopped. The shipped build
        /// drew the Boot screen and sat there forever - every screen in spec 8.4 unreachable, not
        /// one trial run - while 126 PlayMode tests were green, because each of them called
        /// BeginSession itself.
        ///
        /// So this one MUST NOT. It reloads the scene with the auto-start armed, touches nothing,
        /// and waits. If SessionController.Start is deleted, this is what goes red.
        ///
        /// The session it starts uses WebBridge.EditorQueryOverride, which is a valid patient and
        /// tier by design, so the boot gate passes and the flow stops at the instructions gate.
        /// </summary>
        [UnityTest]
        public IEnumerator TheShippedSceneStartsItsOwnSessionWithNobodyCallingBeginSession()
        {
            SessionController.SuppressAutoStartForTests = false;
            yield return SceneManager.LoadSceneAsync("MainGame", LoadSceneMode.Single);

            var controller = UnityEngine.Object.FindFirstObjectByType<SessionController>();
            Assert.IsNotNull(controller, "MainGame.unity must contain a SessionController.");

            float deadline = Time.realtimeSinceStartup + 20f;
            while (controller.CurrentPhase == SessionController.Phase.Boot)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail(
                        "The scene has been running for 20 s and is still on the Boot screen. " +
                        "Nothing in it starts a session, so the instrument does not run: no " +
                        "instructions, no practice, no trial, no telemetry. This test deliberately " +
                        "does not call BeginSession - that is the whole point of it.");
                yield return null;
            }

            Assert.AreEqual(SessionController.Phase.Instructions, controller.CurrentPhase,
                "the scene started something, but not the flow spec 8.1 describes");
        }

        // ------------------------------------------- fix round 1 B2: the gates have producers

        /// <summary>
        /// Both gates, opened by a button the patient can actually press.
        ///
        /// The only thing that released a gate was a method called AdvanceFromGateForTests, with a
        /// doc comment claiming it was wired to the ready button. It was not wired to anything:
        /// BuildMainGameScene contained zero occurrences of onClick and all three m_OnClick blocks
        /// in the saved scene were empty. The instructions screen had no button at all, and the
        /// ready button lives on a screen that is INACTIVE while the instructions gate is open - so
        /// wiring that button alone would still have stopped the session dead at Instructions.
        ///
        /// Home has no dedicated "start" button any more (removed) - a tier button both picks the
        /// tier and releases the gate straight into the scored block (no Guided Tutorial, no
        /// Practice, no separate Ready gate on this path any more), so this presses TierEasyButton
        /// to prove the SAME thing the old InstructionsButton press used to. ReadyButton still
        /// exists (it is the blur-pause resume control - see ABlurPausesTheBlockAndResumesFrom
        /// TheNextTrial), just not on this path.
        ///
        /// Driven through Button.OnPointerClick, so a button on a hidden screen fails here.
        /// </summary>
        [UnityTest]
        public IEnumerator TheGateButtonsAreWhatAdvanceTheSession()
        {
            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);

            Assert.IsTrue(_refs.InstructionsScreen.activeSelf,
                "the instructions gate is open but the instructions screen is not the one showing");

            Click(_refs.TierEasyButton);

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Scored,
                "the scored block to start when a tier button was pressed", 10f);
        }


        // ------------------------------------------------- spec 9.3: backgrounding (brief A4/A5)

        /// <summary>
        /// THE case spec 9.3 names: "the patient never saw the card". The card is on screen during
        /// the reference, blank and probe phases, when IsAwaitingResponse is FALSE - so a guard on
        /// IsAwaitingResponse leaves exactly this trial scoreable and grades the patient on a card
        /// they did not see. The gate has to be IsTrialInFlight.
        /// </summary>
        [UnityTest]
        public IEnumerator ABlurBeforeThePromptOpensInvalidatesTheTrialThePatientNeverSaw()
        {
            _controller.BeginSession();
            yield return PlayIntoTheScoredBlock();

            // In flight, card on screen, prompt not yet opened: the probe window.
            yield return WaitUntil(
                () => _controller.Runner.IsTrialInFlight &&
                      _controller.Runner.PromptOpenedFrameForTests < 0,
                "a trial in flight before its prompt opened");

            Assert.IsFalse(_controller.Runner.IsAwaitingResponse,
                "this test is only meaningful while IsAwaitingResponse is false");

            int before = _controller.AllTrials.Count;
            _controller.OnVisibilityChangedForTests(false);
            _controller.OnVisibilityChangedForTests(true);

            yield return WaitUntil(() => _controller.AllTrials.Count > before,
                                   "the blurred trial to finish");

            Assert.AreEqual(TrialOutcome.Invalidated, _controller.AllTrials[before].Outcome,
                "a trial blurred during the probe phase was still scored");

            yield return PlayThrough(Answer.No);

            Assert.AreEqual(TrialsVoidedPerBlur,
                _controller.AllTrials.Count(t => t.Outcome == TrialOutcome.Invalidated),
                "a blur voids the interrupted trial AND the n that follow it - see " +
                "SessionController.ContaminatedTrialsAfterAnInterruption");
        }

        /// <summary>
        /// What one blur costs, at the tier these tests run (4, so n = 1).
        ///
        /// 1 + n, not 1. In SingleCard mode the only card a patient sees during trial t is the
        /// PROBE, stream[t+n] - which is the REFERENCE of trial t+n. So voiding trial t for a blur
        /// leaves trial t+n asking the patient to compare against a card they may never have seen,
        /// and the trials in between must hold their reference across a pause of unbounded,
        /// patient-controlled length. Scoring any of them measures nothing.
        /// </summary>
        private const int TrialsVoidedPerBlur = 2;

        /// <summary>
        /// Renamed in fix round 1. It used to be ...InvalidatesThatTrialOnly and asserted exactly
        /// that, which pinned the defect: see TrialsVoidedPerBlur.
        /// </summary>
        [UnityTest]
        public IEnumerator ABlurWhileThePromptIsOpenVoidsThatTrialAndTheOnesItContaminated()
        {
            _controller.BeginSession();
            yield return PlayIntoTheScoredBlock();

            yield return WaitUntil(() => _controller.Runner.IsAwaitingResponse, "an open prompt");

            int before = _controller.AllTrials.Count;
            _controller.OnVisibilityChangedForTests(false);
            _controller.OnVisibilityChangedForTests(true);

            yield return WaitUntil(() => _controller.AllTrials.Count > before,
                                   "the blurred trial to finish");
            Assert.AreEqual(TrialOutcome.Invalidated, _controller.AllTrials[before].Outcome);

            yield return PlayThrough(Answer.No);

            Assert.AreEqual(TrialsVoidedPerBlur,
                _controller.AllTrials.Count(t => t.Outcome == TrialOutcome.Invalidated));

            // The contaminated trial is the one immediately after the interrupted one, and it is
            // still SHOWN - skipping it would break the chain for every trial after it too, because
            // each probe is a later reference.
            Assert.AreEqual(TrialOutcome.Invalidated, _controller.AllTrials[before + 1].Outcome,
                "the trial whose reference was on screen during the blur was scored anyway");
        }

        /// <summary>
        /// Spec 9.3 asks for four things, not one: invalidate, exclude from scoring, PAUSE, and
        /// RESUME FROM THE NEXT TRIAL. Re-running the invalidated plan item would show the patient a
        /// card they have now seen, which is a different trial from the one scheduled.
        ///
        /// Fix round 1 changed two things here. The pause is now cleared through the READY BUTTON,
        /// because the pause reuses the same gate the ready screen does and that gate had no
        /// producer in the shipped build - a paused session could never have resumed in front of a
        /// patient. And the invalidated count is TrialsVoidedPerBlur, not 1: this test used to
        /// assert 1 and was the thing pinning the wrong behaviour in place. Resuming from the next
        /// trial is right; scoring that next trial is not, because in an n-back the trial after the
        /// discarded one is not independent of it.
        /// </summary>
        [UnityTest]
        public IEnumerator ABlurPausesTheBlockAndResumesFromTheNextTrial()
        {
            _controller.BeginSession();
            yield return PlayIntoTheScoredBlock();

            yield return WaitUntil(() => _controller.Runner.IsAwaitingResponse, "an open prompt");

            int before = _controller.AllTrials.Count;
            _controller.OnVisibilityChangedForTests(false);
            _controller.OnVisibilityChangedForTests(true);

            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Paused,
                                   "the session to pause");

            Assert.IsFalse(_controller.Runner.IsTrialInFlight,
                "the session paused with a trial still running");
            Assert.IsFalse(_refs.ResponsePanel.blocksRaycasts,
                "the response panel is still raycast-live while the session is paused");

            int atPause = _controller.AllTrials.Count;
            Assert.AreEqual(before + 1, atPause, "the interrupted trial should have been recorded once");

            // Nothing advances while paused: the patient controls when measurement resumes.
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(SessionController.Phase.Paused, _controller.CurrentPhase);
            Assert.AreEqual(atPause, _controller.AllTrials.Count);

            // Through the button on the paused screen, not through the method. In production this
            // is the only way out of a pause.
            Assert.IsTrue(_refs.ReadyScreen.activeSelf, "the pause does not show a screen with a button on it");
            Click(_refs.ReadyButton);

            // Asserted BEFORE PlayThrough, which would otherwise open the gate through the method
            // and hide an unwired button. In the shipped build the button is the only way out of a
            // pause, so this is the assertion that says a paused session can resume at all.
            yield return WaitUntil(
                () => _controller.CurrentPhase != SessionController.Phase.Paused,
                "the pause to end when the ready button was pressed", 10f);

            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            Assert.AreEqual(20, scored.Count, "the block must still deliver 20 scored trials");
            CollectionAssert.AreEqual(Enumerable.Range(1, 20).ToList(),
                scored.Select(t => t.Plan.SequenceNo).ToList(),
                "a resumed block re-ran or skipped a plan item instead of continuing from the next one");
            Assert.AreEqual(TrialsVoidedPerBlur, scored.Count(t => t.Outcome == TrialOutcome.Invalidated));
        }

        /// <summary>Exclusion is TrialResult's job already - verified here rather than re-implemented.</summary>
        [UnityTest]
        public IEnumerator AnInvalidatedTrialIsExcludedFromAccuracyAndDPrime()
        {
            _controller.BeginSession();
            yield return PlayIntoTheScoredBlock();
            yield return WaitUntil(() => _controller.Runner.IsAwaitingResponse, "an open prompt");

            _controller.OnVisibilityChangedForTests(false);
            _controller.OnVisibilityChangedForTests(true);

            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_controller.Config, scored);

            Assert.AreEqual(TrialsVoidedPerBlur, clinical.Invalidated);
            Assert.AreEqual(20 - TrialsVoidedPerBlur, clinical.ValidTrials,
                "an invalidated trial still counted toward the valid pool");
            foreach (var voided in scored.Where(t => t.Outcome == TrialOutcome.Invalidated))
                Assert.IsFalse(voided.CountsTowardValidPool);

            // Spec 9.4's data_quality flips above 25% unusable. At tier 2 one blur costs 2 of 20,
            // so a single interruption still yields a usable session; the third one does not. Said
            // out loud because it IS a change - the previous rule cost 1 - and because a clinician
            // reading "low" needs it to mean what it says.
            Assert.AreEqual("ok", clinical.DataQuality);
        }

        // --------------------------------------------------- task 17 / spec 6.2a: priming display

        /// <summary>
        /// R66: SingleCard presentation (tier 4/5) shows each stream card exactly once, so before
        /// this fix trial 1 asked the patient to judge against stream[0..n-1] - cards no trial
        /// ever put on screen. Tier 5 is used here (n=2) so a single card is not mistakeable for
        /// coincidence.
        /// </summary>
        [UnityTest]
        public IEnumerator APrimingBeatShowsStreamZeroThroughNMinusOneBeforeTheFirstTrial()
        {
            _controller.QueryOverrideForTests = "?patient_id=test-patient&tier=5";
            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);
            _controller.AdvanceFromGateForTests();

            yield return WaitUntil(() => _controller.LastScheduleForTests != null,
                "the practice block's schedule to be built");
            var schedule = _controller.LastScheduleForTests;
            Assert.AreEqual(2, schedule.NBack, "tier 5 must supply two priming cards for this test");

            yield return WaitUntil(() => _controller.Runner != null && _controller.Runner.IsTrialInFlight,
                "the first trial to start");

            CollectionAssert.AreEqual(
                new List<int> { schedule.Stream[0], schedule.Stream[1] },
                _controller.PrimingCardsShownForTests,
                "priming did not show stream[0..n-1], in order, before the first trial");

            Assert.AreEqual(0, _controller.AllTrials.Count,
                "a TrialResult existed before the first trial had even started");
        }

        /// <summary>
        /// The priming cards are shown, not scored: no TrialResult is produced for them and the
        /// block's trial count is unaffected. Run at tier 5, where a defect that counted priming
        /// as trials would inflate 20 scored trials to 22. No practice trials at all here - the
        /// main path never runs the Guided Tutorial/Practice block.
        /// </summary>
        [UnityTest]
        public IEnumerator PrimingCardsNeverBecomeTrialResults()
        {
            _controller.QueryOverrideForTests = "?patient_id=test-patient&tier=5";
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.AreEqual(0, _controller.AllTrials.Count(t => t.Plan.IsPractice),
                "the main path should never run practice trials at all");
            Assert.AreEqual(20, _controller.AllTrials.Count(t => !t.Plan.IsPractice),
                "priming cards leaked into the scored trial count");
        }

        /// <summary>
        /// Tier 1 (ReshowReference) needs no priming: every trial already re-shows its own
        /// reference, so there is no unseen-reference case (structure.md 6.2a). The first card
        /// CardView ever shows once the block starts must be trial 1's own reference, with
        /// nothing shown before it.
        /// </summary>
        [UnityTest]
        public IEnumerator AReshowReferenceBlockRunsNoPrimingBeatsBeforeTrialOne()
        {
            _controller.QueryOverrideForTests = "?patient_id=test-patient&tier=1";
            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);
            _controller.AdvanceFromGateForTests();

            yield return WaitUntil(() => _controller.LastScheduleForTests != null,
                "the practice block's schedule to be built");
            var schedule = _controller.LastScheduleForTests;
            Assert.AreEqual(PresentationMode.ReshowReference, _controller.Config.Presentation,
                "this test is only meaningful at tier 1");

            int? firstShown = null;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (firstShown == null)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("no card was ever shown");
                firstShown = _controller.CardView.CurrentCardIndex;
                yield return null;
            }

            Assert.AreEqual(schedule.Trials[0].ReferenceCardIndex, firstShown,
                "a card other than trial 1's own reference was shown first in a ReshowReference " +
                "block - a priming beat leaked into a tier that needs none");
            Assert.AreEqual(0, _controller.PrimingCardsShownForTests.Count,
                "a ReshowReference (reshow tier) block logged priming beats; RunBlock's presentation " +
                "guard should have kept RunPriming from ever being called");
        }

        /// <summary>
        /// A blur while the first priming card is on screen must not fall into the ordinary
        /// trial-interruption pause: nothing has been scored yet and there is no trial to resume
        /// from (SessionController.OnVisibilityChanged's _isPriming branch). Instead priming
        /// discards the interrupted pass and starts over from stream[0].
        ///
        /// Proven through PrimingCardsShownForTests rather than by sampling CardView over time:
        /// the restarted pass re-displays stream[0] with the SAME index as the interrupted one,
        /// so nothing about the sprite on screen changes at the instant of restart - only the
        /// log of what was shown, in order, reveals the repeat.
        /// </summary>
        [UnityTest]
        public IEnumerator ABlurDuringPrimingRestartsFromStreamZeroInsteadOfPausing()
        {
            _controller.QueryOverrideForTests = "?patient_id=test-patient&tier=5";
            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);
            _controller.AdvanceFromGateForTests();

            yield return WaitUntil(() => _controller.LastScheduleForTests != null,
                "the practice block's schedule to be built");
            var schedule = _controller.LastScheduleForTests;
            Assert.AreEqual(2, schedule.NBack, "tier 5 must supply two priming cards for this test");

            // Blur while the FIRST priming card is showing.
            yield return WaitUntil(() => _controller.PrimingCardsShownForTests.Count >= 1,
                "the first priming card to be shown");

            _controller.OnVisibilityChangedForTests(false);
            _controller.OnVisibilityChangedForTests(true);

            yield return WaitUntil(() => _controller.Runner != null && _controller.Runner.IsTrialInFlight,
                "the first trial to start once priming has restarted and finished",
                timeoutSeconds: 30f);

            // Checked AFTER priming has run to completion, not only right after the blur: the
            // wrong-mechanism bug this guards against (falling into the ordinary end-of-trial
            // pause) would not flip CurrentPhase to Paused until a trial had run and completed -
            // which happens inside the wait above - so asserting only immediately after the blur
            // would not have caught it.
            Assert.AreNotEqual(SessionController.Phase.Paused, _controller.CurrentPhase,
                "a blur during priming pulled the block into the ordinary trial-interruption pause");

            // Without the restart the log would read exactly [stream0, stream1]. The repeated
            // stream0 is what proves the interrupted pass was discarded and priming began again,
            // rather than resuming from where it left off or skipping ahead to stream1.
            CollectionAssert.AreEqual(
                new List<int> { schedule.Stream[0], schedule.Stream[0], schedule.Stream[1] },
                _controller.PrimingCardsShownForTests,
                "a blur during priming did not restart the sequence from stream[0]");

            // The session must still recover fully: a restart costs one extra priming beat, not
            // any trial. No practice trials at all - the main path never runs the Guided
            // Tutorial/Practice block.
            yield return PlayThrough(Answer.No);
            Assert.AreEqual(0, _controller.AllTrials.Count(t => t.Plan.IsPractice));
            Assert.AreEqual(20, _controller.AllTrials.Count(t => !t.Plan.IsPractice));
        }

        // ------------------------------------------------------------- brief A2/A9: the detectors

        /// <summary>
        /// The browser-side latch, driven through the same editor seam WebBridge exposes for it.
        /// The jslib half cannot be proven here - no WebGL build module - but the managed half, and
        /// the controller's reaction to it, can.
        /// </summary>
        [UnityTest]
        public IEnumerator TheHiddenLatchAloneInvalidatesTheTrialInFlight()
        {
            _controller.BeginSession();
            yield return PlayIntoTheScoredBlock();
            yield return WaitUntil(() => _controller.Runner.IsTrialInFlight, "a trial in flight");

            int before = _controller.AllTrials.Count;
            OneBack.Platform.WebBridge.SimulateTabHiddenForTesting();

            yield return WaitUntil(() => _controller.AllTrials.Count > before, "the trial to finish");
            Assert.AreEqual(TrialOutcome.Invalidated, _controller.AllTrials[before].Outcome,
                "the hidden latch did not reach the trial runner");
        }

        /// <summary>
        /// WallClockGapDetector documents a once-per-FRAME contract. A caller that ticks once per
        /// TRIAL sees a gap on every trial - the trial is always longer than the 1000 ms threshold -
        /// invalidates all 20, flips spec 9.4's data_quality, and yields a session worth nothing. No
        /// unit test of the detector notices, because its own tests tick in a tight loop.
        /// </summary>
        [UnityTest]
        public IEnumerator TheControllerTicksTheGapDetectorOncePerFrame()
        {
            _controller.BeginSession();
            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 15f);

            // Sampled inside one gate wait: the controller re-baselines the detector when a gate is
            // RELEASED, so this window has no Reset() in it.
            var detector = _controller.GapDetector;
            Assert.IsNotNull(detector, "the controller exposes no gap detector");

            long ticksBefore = detector.TickCount;
            int frameBefore = Time.frameCount;

            for (int i = 0; i < 30; i++) yield return null;

            long ticksAfter = detector.TickCount;
            int frameAfter = Time.frameCount;

            Assert.AreEqual(frameAfter - frameBefore, ticksAfter - ticksBefore,
                "Tick() is not being called once per frame. " + detector.Diagnostics);
            Assert.IsFalse(detector.CadenceLooksWrong, detector.Diagnostics);
        }

        [UnityTest]
        public IEnumerator AFullSessionNeverReportsABadTickCadence()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.IsFalse(_controller.GapDetector.CadenceLooksWrong,
                _controller.GapDetector.Diagnostics);
            Assert.AreEqual(0, _controller.AllTrials.Count(t => t.Outcome == TrialOutcome.Invalidated),
                "an undisturbed session invalidated trials: " + _controller.GapDetector.Diagnostics);
        }

        // ------------------------------------------------------------------ brief A6: no blocking

        /// <summary>
        /// Spec 9.2: "the patient is never blocked on the network". UnityWebRequestSink.FlushQueue
        /// bounds itself at 3 sessions x one 10 s attempt, but its doc comment is explicit that the
        /// caller must not await it - and awaiting is the one thing that reintroduces the block the
        /// bound was designed to remove. Here the flush transport never completes at all.
        /// </summary>
        [UnityTest]
        public IEnumerator TheBootPathReachesInstructionsWithoutWaitingForASlowFlush()
        {
            bool transportStarted = false;

            IEnumerator NeverCompletes(string body, Action<bool> onResult)
            {
                transportStarted = true;
                while (true) yield return null;
            }

            var queue = new OfflineQueue(new MemoryStore());
            queue.Enqueue("{\"session_id\":\"left-over-from-a-previous-boot\"}");

            _controller.Sink = new UnityWebRequestSink(
                "https://example.invalid", queue, NeverCompletes, seconds => null);

            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen while a queued session is still in flight", 20f);

            Assert.IsTrue(transportStarted,
                "the queue flush never started, so this test proved nothing about not awaiting it");
        }

        // ------------------------------------------------------- brief A3: continuous abandon stage

        /// <summary>
        /// Spec 9.3's "patient closes the tab". Staging cannot happen AT the moment of hiding - the
        /// player loop is already suspended - so the snapshot is refreshed while the game runs and
        /// the jslib's pagehide listener beacons whatever was last staged, with no managed code
        /// involved at unload.
        /// </summary>
        [UnityTest]
        public IEnumerator AnAbandonSnapshotIsRestagedAsTrialsAccumulate()
        {
            _controller.BeginSession();

            // Practice does not start until the patient clears the instructions gate, so a wait
            // that never releases it sits at Instructions until the timeout.
            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);

            // Staged ONCE AT SESSION START too, not first after trial 1 completes. A tab closed on
            // the instructions screen used to beacon nothing at all - not even the patient identity
            // - which is the window spec 9.3's "partial data beats none" can least afford to lose.
            Assert.IsNotNull(_sink.LastStagedJson,
                "nothing is staged before the first trial finishes, so a tab closed on the " +
                "instructions screen reports nothing whatsoever");
            StringAssert.Contains("\"patient_id\":\"test-patient\"", _sink.LastStagedJson);

            _controller.AdvanceFromGateForTests();

            // Practice trials no longer time out on their own (TrialRunner.Run's
            // unlimitedResponseTime, set for practice - see SessionController.RunBlock), so this
            // test has to actively answer each prompt instead of waiting for the old
            // response-window timeout to complete trials for it. The answer itself doesn't matter -
            // this test only cares that trials accumulate and the snapshot changes.
            yield return AnswerUntil(() => _controller.AllTrials.Count >= 1, "the first trial");
            // The stage happens in the same statement run as the trial being recorded.
            string afterFirst = _sink.LastStagedJson;

            Assert.IsNotNull(afterFirst,
                "nothing was staged after the first trial; a tab closed here would report nothing");
            StringAssert.Contains("\"session_status\":\"abandoned\"", afterFirst);

            yield return AnswerUntil(() => _controller.AllTrials.Count >= 3, "three trials");
            string afterThird = _sink.LastStagedJson;

            Assert.AreNotEqual(afterFirst, afterThird,
                "the staged snapshot never changed, so it is staged once rather than continuously");

            IEnumerator AnswerUntil(Func<bool> condition, string what)
            {
                float deadline = Time.realtimeSinceStartup + 60f;
                while (!condition())
                {
                    if (Time.realtimeSinceStartup > deadline)
                        Assert.Fail($"timed out waiting for {what}; phase={_controller.CurrentPhase}");

                    AdvanceDobbyIfWaiting();

                    if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                    {
                        yield return PastTheAnticipationThreshold();
                        if (_controller.Runner.IsAwaitingResponse)
                            _controller.Runner.SubmitAnswer(Answer.No);
                    }

                    yield return null;
                }
            }
        }

        /// <summary>
        /// The CONTROLLER clears it. That distinction is the whole of fix-round-1's S3.
        ///
        /// This test used to run against StubSink, which clears its own snapshot inside Send() on
        /// success - as does UnityWebRequestSink. So the property held, and no change to
        /// SessionController could ever have made this red, while the test's name and its section
        /// header both said it covered SessionController. It was a test of the sink.
        ///
        /// The sink below deliberately does NOT self-clear, so the only thing that can produce a
        /// cleared snapshot here is SessionController calling ClearStagedSnapshot itself.
        /// </summary>
        [UnityTest]
        public IEnumerator ACompletedSessionClearsTheStagedAbandonSnapshot()
        {
            var sink = new SinkThatNeverClearsItself();
            _controller.Sink = sink;

            _controller.BeginSession();
            yield return PlayThrough(Answer.No);
            yield return new WaitForSecondsRealtime(0.5f);

            Assert.IsNotNull(sink.LastSentJson, "the session never sent its record at all");
            Assert.IsNull(sink.LastStagedJson,
                "a completed session left an abandoned snapshot armed for the browser to beacon. " +
                "SessionController must clear it when the real send reports success; relying on " +
                "the sink to clear its own is a property no change to the controller can break.");
            Assert.AreEqual(1, sink.ClearCount);
        }

        /// <summary>
        /// A sink with the staging behaviour of the real ones and none of their self-cleaning.
        /// </summary>
        private sealed class SinkThatNeverClearsItself : ITelemetrySink
        {
            public string LastSentJson { get; private set; }
            public string LastStagedJson { get; private set; }
            public int ClearCount { get; private set; }

            public IEnumerator Send(SessionPayload payload, Action<bool> onComplete)
            {
                LastSentJson = AbandonSnapshot.SerializeWithStatus(payload, null);
                yield return null;
                onComplete?.Invoke(true);
            }

            public void StageAbandonSnapshot(SessionPayload payload) =>
                LastStagedJson = AbandonSnapshot.Serialize(payload);

            public void ClearStagedSnapshot()
            {
                LastStagedJson = null;
                ClearCount++;
            }
        }

        // ------------------------------------------------------------- brief A8: pre-prompt raycast

        /// <summary>
        /// The hazard is real and this assertion is honest about WHO closes it, which the previous
        /// version was not.
        ///
        /// ResponsePanel ships saved OPEN - a CanvasGroup at its defaults, alpha 1, interactable,
        /// blocksRaycasts (MainGame.unity). A tap on a live button nothing is listening to gives the
        /// patient the pressed-colour tint for a press that is never recorded.
        ///
        /// WHAT DELIVERS THE PROPERTY IS TrialRunner, not SessionController. Run()'s first
        /// synchronous act is ClosePrompt(), and no rendered frame falls between
        /// _refs.Show(TrialScreen) and that call, so there is no observable window for
        /// SessionController.ClosePromptSurface to close. Fix round 1 proved that by mutation:
        /// disabling ClosePromptSurface at every call site, boot through pause, left the old version
        /// of this test GREEN. It was named for a guard it could not see. The controller still calls
        /// ClosePromptSurface as belt and braces - see the comment there - but this test does not
        /// claim to cover it, and deleting it will not turn this red.
        ///
        /// This test's helpers never simulate a dialogue-advance tap, so it only reaches Instructions
        /// -> Practice at all because SessionController.SkipGuidedTutorialForTests defaults true here
        /// (see its doc comment). That is a real, load-bearing coupling, not an implementation detail
        /// - if that default ever flips, this test needs to drive the tutorial or set the flag itself,
        /// not silently start hanging.
        /// </summary>
        [UnityTest]
        public IEnumerator TheResponsePanelIsNeverRaycastLiveOnAVisibleTrialScreenBeforeAPrompt()
        {
            _controller.BeginSession();

            bool sawTheTrialScreen = false;
            float deadline = Time.realtimeSinceStartup + 60f;

            while (_controller.Runner == null || _controller.Runner.PromptOpenedFrameForTests < 0)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"no prompt ever opened; phase={_controller.CurrentPhase}");

                ReleaseGateIfOpen();

                if (_refs.TrialScreen.activeSelf)
                {
                    sawTheTrialScreen = true;
                    Assert.IsFalse(_refs.ResponsePanel.blocksRaycasts,
                        "the response panel is raycast-live on a visible trial screen before any " +
                        "prompt has opened");
                    Assert.IsFalse(_refs.ResponsePanel.interactable,
                        "the response panel is interactable before any prompt has opened");
                }

                yield return null;
            }

            Assert.IsTrue(sawTheTrialScreen, "the trial screen was never seen; this test was vacuous");
        }

        /// <summary>
        /// The companion to the raycastTarget-flag check in MainGameSceneTests
        /// (OnlyTheAdvanceButtonRaycastsAnywhereUnderTheDialogueBox) - that test pins the flags this
        /// one exercises the actual GraphicRaycaster against, through the real Guided Tutorial, in a
        /// live scene. Neither test alone would have caught the bug this guards: a flag check misses
        /// a raycast-ordering regression that doesn't touch raycastTarget at all, and driving input
        /// via ExecuteEvents.Execute (as Click() above does) or RaisePressedForTests targets a
        /// GameObject directly - it never asks "what does the GraphicRaycaster actually hit at this
        /// screen point", which is exactly how the DialogueBox's background/name plate/portrait/body
        /// text/indicator silently swallowed every tap meant for the real Yes/No buttons while every
        /// other test in this project kept passing.
        /// </summary>
        [UnityTest]
        public IEnumerator ARealRaycastAtTheYesButtonDuringTheGuidedTutorialHitsTheYesButton()
        {
            // Restored unconditionally in RestoreTheAutoStart - see the comment there for why this
            // is not a try/finally around the yields below.
            SessionController.SkipGuidedTutorialForTests = false;

            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen");

            // The Guided Tutorial is no longer on the main path - only "how to play" reaches it.
            Click(_refs.HowToPlayButton);

            yield return WaitUntil(() => _refs.DialogueBox.activeSelf,
                "the Guided Tutorial's dialogue box to appear");

            // T-01, T-02 (two plain advance taps), the have-you-played-before question (answered
            // "no" here so the walkthrough continues to T-07, which is this test's actual target),
            // T-03, T-04 (first card), then the 2s*Scale gap beat, then T-06 (second card), then
            // T-07 itself (the question line is tap-gated too, per
            // docs/practice-tutorial-script.md's revised T-07: advance on tap, THEN the box fades
            // out, THEN the real Yes/No buttons appear - see
            // GuidedTutorialRunner.Run/DialogueController.HideAnimated). Each tap here waits for the
            // body text to equal that beat's exact string rather than polling
            // DialogueAdvanceIndicator.activeSelf: Unity's coroutine engine can flatten a
            // WaitForAdvance() finishing and the next beat's WaitForAdvance() starting into the same
            // Update, so a boolean ready/consumed handshake can be missed entirely by a test
            // coroutine that only samples once per frame. Show() sets a NEW distinct string per beat
            // synchronously before WaitForAdvance() begins, so text equality is monotonic and cannot
            // be silently skipped the way a toggling boolean can. The gap beat (TutorialGap) is
            // time-gated, not tap-gated, so it is not in this list - waiting for the next tap's text
            // (SecondCard) naturally waits out the gap first.
            yield return TapThroughBeat(MascotDialogueStrings.TutorialGreeting.Text, waitForEntranceAnimation: true);
            yield return TapThroughBeat(MascotDialogueStrings.TutorialSelfIntro.Text);
            yield return TapThroughBeat(MascotDialogueStrings.TutorialHavePlayedBefore.Text);

            // The tap above only starts the box's fade-out; the response panel does not open until
            // that finishes. Answering "no" continues into the walkthrough so T-07's own real
            // raycast check below - the actual point of this test - is still reached.
            yield return WaitUntil(() => _refs.ResponsePanel.blocksRaycasts,
                "the have-you-played-before question to open the response panel");
            _refs.NoPress.RaisePressedForTests();
            yield return WaitUntil(() => !_refs.ResponsePanel.blocksRaycasts,
                "the response panel to close after answering \"no\"");

            yield return TapThroughBeat(MascotDialogueStrings.TutorialLeadIn.Text);
            yield return TapThroughBeat(MascotDialogueStrings.TutorialFirstCard.Text);
            yield return TapThroughBeat(MascotDialogueStrings.TutorialSecondCard.Text);
            yield return TapThroughBeat(MascotDialogueStrings.TutorialQuestion.Text);

            // The tap above only starts the box's fade-out (DialogueCloseAnimationMs); the response
            // panel does not open until that finishes, so this also waits out the animation.
            yield return WaitUntil(() => _refs.ResponsePanel.blocksRaycasts,
                "the tutorial's answer prompt to open the response panel");
            yield return WaitUntil(() => !_refs.DialogueBox.activeSelf,
                "the dialogue box to finish fading out before the answer prompt");

            var raycaster = _refs.YesButton.GetComponentInParent<GraphicRaycaster>();
            Assert.IsNotNull(raycaster, "no GraphicRaycaster above YesButton in the real scene");

            var eventData = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, _refs.YesButton.transform.position),
            };
            var hits = new List<RaycastResult>();
            raycaster.Raycast(eventData, hits);

            Assert.That(hits, Is.Not.Empty,
                "nothing was hit at YesButton's screen position during the tutorial's prompt");
            Assert.AreEqual(_refs.YesButton.gameObject, hits[0].gameObject,
                $"the topmost real raycast hit at YesButton's position was " +
                $"'{hits[0].gameObject.name}', not YesButton itself - something in the dialogue " +
                "box is occluding the real answer button from actual pointer input.");

            // Let the coroutine finish rather than leaving BeginSession running past the test.
            _refs.YesPress.RaisePressedForTests();

            // T-01 alone eases in (DialogueController.ShowAnimated - GuidedTutorialRunner's
            // greeting entrance), so Show() setting the text and WaitForAdvance() actually starting
            // are no longer guaranteed to land in the same frame the way every other beat's plain
            // Show() does: the fade can take more than one frame depending on real elapsed time.
            // Waiting for the indicator here (safe only for that one beat, since it is the box's
            // very first activation - no prior toggle history to race against) confirms
            // WaitForAdvance() has actually begun before tapping.
            IEnumerator TapThroughBeat(string expected, bool waitForEntranceAnimation = false)
            {
                yield return WaitUntil(() => _refs.DialogueBodyText.text == expected,
                    $"\"{expected}\" to be shown");

                if (waitForEntranceAnimation)
                {
                    yield return WaitUntil(() => _refs.DialogueAdvanceIndicator.activeSelf,
                        "the greeting's entrance animation to finish and WaitForAdvance to start");
                }

                Click(_refs.DialogueAdvanceButton);
            }
        }

        // ------------------------------------------------------------------------- the skip button
        //
        // The Guided Tutorial and Practice trials no longer sit on the main path at all - a tier
        // button on Home goes straight to the scored block (see OnTierButtonPressed). Both are
        // reachable only through the "how to play" demo (RunHowToPlayDemo), which always returns
        // to Home when it ends - so both skip tests below trigger the demo first, and their
        // destination assertion is "back on Home", never "Scored".

        /// <summary>
        /// Pressing SkipButton during the Guided Tutorial (inside the "how to play" demo), then
        /// confirming "yes", should skip the rest of the walkthrough and the 4 Practice trials,
        /// straight back to Home. The confirm cuts whatever beat is on screen (T-01 here) short
        /// instantly (DialogueController.SkipCurrentLine) rather than waiting for a real tap on it
        /// first, so no further AdvanceDobbyIfWaiting taps are needed to clear the tutorial.
        /// </summary>
        [UnityTest]
        public IEnumerator PressingSkipDuringTheHowToPlayTutorialAndConfirmingYesReturnsToHome()
        {
            SessionController.SkipGuidedTutorialForTests = false;

            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen");

            Click(_refs.HowToPlayButton);

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Tutorial,
                "the tutorial phase to start");
            yield return WaitUntil(() => _refs.DialogueBox.activeSelf,
                "the Guided Tutorial's dialogue box to appear");
            Assert.IsTrue(_refs.SkipButton.gameObject.activeSelf,
                "the skip button should be visible during the tutorial");

            Click(_refs.SkipButton);
            yield return WaitUntil(() => _refs.SkipConfirmPanel.activeSelf,
                "the skip confirmation panel to open");
            Assert.AreEqual(Strings.SkipConfirmQuestion(isTutorial: true), _refs.SkipConfirmText.text);

            Click(_refs.SkipConfirmYesButton);
            yield return WaitUntil(() => !_refs.SkipConfirmPanel.activeSelf,
                "the confirm panel to close after answering");

            float deadline = Time.realtimeSinceStartup + 20f;
            while (_controller.CurrentPhase == SessionController.Phase.Tutorial)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail("the tutorial never finished after the skip was confirmed");
                AdvanceDobbyIfWaiting();
                yield return null;
            }

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the demo to return to Home once the tutorial is skipped", 15f);

            Assert.IsTrue(_refs.InstructionsScreen.activeSelf, "Home should be showing again");
            Assert.IsFalse(_refs.SkipButton.gameObject.activeSelf,
                "the skip button should hide once back on Home");
            Assert.AreEqual(0, _controller.AllTrials.Count(t => t.Plan.IsPractice),
                "skipping the tutorial via SkipButton should mean no practice trials ran either");
        }

        /// <summary>
        /// Pressing SkipButton during Practice (inside the "how to play" demo), then confirming
        /// "yes", should skip the remaining Practice trials, straight back to Home. The skip is
        /// picked up cooperatively at RunBlock's own per-trial loop boundary, not instantly -
        /// whatever trial is currently in flight (if any - pressing this as soon as Practice
        /// starts may catch none at all) still needs to be answered and finish normally first, so
        /// this keeps answering trials exactly as normal until the demo returns to Home.
        /// </summary>
        [UnityTest]
        public IEnumerator PressingSkipDuringHowToPlayPracticeAndConfirmingYesReturnsToHome()
        {
            _controller.BeginSession();

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen");

            Click(_refs.HowToPlayButton);

            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Practice,
                "the practice phase to start");
            Assert.IsTrue(_refs.SkipButton.gameObject.activeSelf,
                "the skip button should be visible during practice");

            Click(_refs.SkipButton);
            yield return WaitUntil(() => _refs.SkipConfirmPanel.activeSelf,
                "the skip confirmation panel to open");
            Assert.AreEqual(Strings.SkipConfirmQuestion(isTutorial: false), _refs.SkipConfirmText.text);

            Click(_refs.SkipConfirmYesButton);
            yield return WaitUntil(() => !_refs.SkipConfirmPanel.activeSelf,
                "the confirm panel to close after answering");

            float deadline = Time.realtimeSinceStartup + 30f;
            while (_controller.CurrentPhase != SessionController.Phase.Instructions)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail("the demo never returned to Home after the skip was confirmed; " +
                                $"phase={_controller.CurrentPhase}");

                AdvanceDobbyIfWaiting();
                if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                {
                    yield return PastTheAnticipationThreshold();
                    if (_controller.Runner.IsAwaitingResponse)
                        _controller.Runner.SubmitAnswer(Answer.No);
                }

                yield return null;
            }

            Assert.IsTrue(_refs.InstructionsScreen.activeSelf, "Home should be showing again");
            Assert.IsFalse(_refs.SkipButton.gameObject.activeSelf,
                "the skip button should hide once back on Home");
            Assert.Less(_controller.AllTrials.Count(t => t.Plan.IsPractice), 4,
                "skipping practice should leave fewer than 4 practice trials recorded");
        }

        // ------------------------------------------------------------------ spec 9.3: the asset gate

        [UnityTest]
        public IEnumerator TheCatalogIsUnlockedByTheBootGateBeforeAnyCardIsShown()
        {
            _controller.BeginSession();
            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 15f);

            Assert.IsTrue(_refs.Catalog.IsValidated,
                "the boot gate did not validate the catalogue, so GetCard would throw mid-trial");
        }

        // ------------------------------------------------- spec 8.4: the instructions example

        /// <summary>
        /// Spec 8.4: Instructions shows "the rule, shown with real card sprites as a worked
        /// example". The slots existed in the scene and nothing ever filled them, so the patient
        /// read the rule next to three empty rectangles.
        ///
        /// Nothing here names a card. Spec section 10 records that a hardcoded card list is what
        /// broke the original prompt doc, so the assertions are about POSITIONS in whatever deck the
        /// folder produced: the slot n places along is the same sprite as the first, which is the
        /// rule itself, and the rest are different.
        ///
        /// Alpha stays at 0, permanently: the worked example is filled (so the sprites are real,
        /// not placeholders) but never shown - "how to play" launches the interactive Guided
        /// Tutorial + Practice trials instead of revealing this text/card row - see
        /// SessionController.ShowHomeScreen and RunHowToPlayDemo.
        /// </summary>
        [UnityTest]
        public IEnumerator TheInstructionsWorkedExampleIsFilledFromTheCardCatalogueButStaysHidden()
        {
            _controller.BeginSession();
            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);

            var cards = _refs.InstructionsExampleCards;
            Assert.That(cards.Length, Is.GreaterThanOrEqualTo(3));

            foreach (var card in cards)
            {
                Assert.IsTrue(card.sprite != null,
                    $"{card.name} is still empty on the instructions screen");
                Assert.AreEqual(0f, card.color.a, 1e-3f,
                    $"{card.name} should stay hidden - the worked example is no longer revealed by " +
                    "any button.");
            }

            int n = _controller.Config.NBack;
            Assert.AreSame(cards[0].sprite, cards[n].sprite,
                "the worked example does not show the repeat the rule is about");
            Assert.That(cards.Select(c => c.sprite).Distinct().Count(), Is.GreaterThan(1),
                "every slot shows the same card, so the example shows no non-repeat");
        }

        // ------------------------------------------------------- the Home screen's "how to play"

        /// <summary>
        /// Pressing HowToPlayButton launches the same Guided Tutorial + Practice trials the real
        /// session runs, as a replayable demo, and returns to Home when it ends - it no longer
        /// reveals the worked-example text/cards inline (see the test above).
        /// </summary>
        [UnityTest]
        public IEnumerator PressingHowToPlayEntersTheGuidedTutorialThenReturnsToHomeWhenPracticeEnds()
        {
            // SkipGuidedTutorialForTests stays at its suite default (true): _tutorial.Run() itself
            // is skipped, same as every other full-flow test in this file, so this only needs to
            // drive the Practice block afterward (AdvanceDobbyIfWaiting + Runner.SubmitAnswer) -
            // not the full interactive walkthrough's own Yes/No prompts.
            _controller.BeginSession();
            yield return WaitUntil(
                () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "the instructions screen", 20f);

            Click(_refs.HowToPlayButton);

            // Not "phase == Tutorial" specifically: with SkipGuidedTutorialForTests true, Tutorial
            // and straight into Practice happen synchronously inside the SAME StartCoroutine call
            // Click() triggers, with no yield between them - by the time this test's own coroutine
            // resumes, CurrentPhase may already read Practice. TrialScreen replacing Home is the
            // stable signal that the demo actually started.
            yield return WaitUntil(
                () => _controller.CurrentPhase != SessionController.Phase.Instructions,
                "how to play to leave the Home screen");
            Assert.IsTrue(_refs.TrialScreen.activeSelf,
                "the trial screen should be showing during the how-to-play demo");
            Assert.IsFalse(_refs.InstructionsScreen.activeSelf,
                "Home should not still be showing once the demo starts");

            float deadline = Time.realtimeSinceStartup + 40f;
            while (_controller.CurrentPhase != SessionController.Phase.Instructions)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail("the how-to-play demo never returned to Home; " +
                                $"phase={_controller.CurrentPhase}");

                AdvanceDobbyIfWaiting();
                if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                {
                    yield return PastTheAnticipationThreshold();
                    if (_controller.Runner.IsAwaitingResponse)
                        _controller.Runner.SubmitAnswer(Answer.No);
                }

                yield return null;
            }

            Assert.IsTrue(_refs.InstructionsScreen.activeSelf,
                "the demo should return to the Home screen when it ends");
            Assert.IsFalse(_refs.SkipButton.gameObject.activeSelf,
                "the skip button should hide once the demo is back on Home");
            Assert.AreEqual(0, _controller.AllTrials.Count(t => !t.Plan.IsPractice),
                "a how-to-play demo should never produce a scored trial");
        }

        // ------------------------------------------------------------------- theme / sound toggles

        /// <summary>
        /// Pressing the Home screen's two setting toggles: the theme button repaints every screen's
        /// "ThemeBackground" rect (ThemeApplier) and its own label flips to describe the new
        /// current theme; the sound button flips AppSettings.SoundEnabled and its label the same
        /// way. AppSettings is reset before and after so this never reads or leaves behind a real
        /// developer's PlayerPrefs value.
        /// </summary>
        [UnityTest]
        public IEnumerator PressingTheThemeAndSoundTogglesFlipsBothSettings()
        {
            AppSettings.ResetForTests();
            try
            {
                _controller.BeginSession();
                yield return WaitUntil(
                    () => _controller.CurrentPhase == SessionController.Phase.Instructions,
                    "the instructions screen");

                Assert.AreEqual(Theme.Light, AppSettings.CurrentTheme,
                    "the shipped default is Light theme");
                var trialBackground = _refs.TrialScreen.transform.Find("ThemeBackground")
                    .GetComponent<Image>();
                var lightColor = trialBackground.color;

                Click(_refs.ThemeToggleButton);

                Assert.AreEqual(Theme.Dark, AppSettings.CurrentTheme,
                    "one tap should flip Light to Dark");
                Assert.AreNotEqual(lightColor, trialBackground.color,
                    "ThemeApplier should have repainted every screen's background, including " +
                    "TrialScreen's - not just the one Home is currently showing");

                Assert.IsTrue(AppSettings.SoundEnabled, "sound should still default on");
                Click(_refs.SoundToggleButton);
                Assert.IsFalse(AppSettings.SoundEnabled, "one tap should turn sound off");
            }
            finally
            {
                AppSettings.ResetForTests();
            }
        }
    }
}
