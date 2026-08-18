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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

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

        private const string ValidQuery = "?patient_id=test-patient&tier=2";

        private SessionController _controller;
        private ScreenRefs _refs;
        private StubSink _sink;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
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

        // ---------------------------------------------------------------- helpers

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

        [UnityTest]
        public IEnumerator AFullSessionRunsFourPracticeAndTwentyScoredTrials()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.AreEqual(4, _controller.AllTrials.Count(t => t.Plan.IsPractice));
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

            Assert.AreEqual(1, _controller.AllTrials.Count(t => t.Outcome == TrialOutcome.Invalidated),
                "exactly the in-flight trial should be invalidated");
        }

        [UnityTest]
        public IEnumerator ABlurWhileThePromptIsOpenInvalidatesThatTrialOnly()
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

            Assert.AreEqual(1, _controller.AllTrials.Count(t => t.Outcome == TrialOutcome.Invalidated));
        }

        /// <summary>
        /// Spec 9.3 asks for four things, not one: invalidate, exclude from scoring, PAUSE, and
        /// RESUME FROM THE NEXT TRIAL. Re-running the invalidated plan item would show the patient a
        /// card they have now seen, which is a different trial from the one scheduled.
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

            _controller.AdvanceFromGateForTests();
            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            Assert.AreEqual(20, scored.Count, "the block must still deliver 20 scored trials");
            CollectionAssert.AreEqual(Enumerable.Range(1, 20).ToList(),
                scored.Select(t => t.Plan.SequenceNo).ToList(),
                "a resumed block re-ran or skipped a plan item instead of continuing from the next one");
            Assert.AreEqual(1, scored.Count(t => t.Outcome == TrialOutcome.Invalidated));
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

            Assert.AreEqual(1, clinical.Invalidated);
            Assert.AreEqual(19, clinical.ValidTrials,
                "an invalidated trial still counted toward the valid pool");
            Assert.IsFalse(scored.Single(t => t.Outcome == TrialOutcome.Invalidated).CountsTowardValidPool);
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
            _controller.AdvanceFromGateForTests();

            yield return WaitUntil(() => _controller.AllTrials.Count >= 1, "the first trial", 60f);
            // The stage happens in the same statement run as the trial being recorded.
            string afterFirst = _sink.LastStagedJson;

            Assert.IsNotNull(afterFirst,
                "nothing was staged after the first trial; a tab closed here would report nothing");
            StringAssert.Contains("\"session_status\":\"abandoned\"", afterFirst);

            yield return WaitUntil(() => _controller.AllTrials.Count >= 3, "three trials", 60f);
            string afterThird = _sink.LastStagedJson;

            Assert.AreNotEqual(afterFirst, afterThird,
                "the staged snapshot never changed, so it is staged once rather than continuously");
        }

        [UnityTest]
        public IEnumerator ACompletedSessionClearsTheStagedAbandonSnapshot()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);
            yield return new WaitForSecondsRealtime(0.5f);

            Assert.IsNull(_sink.LastStagedJson,
                "a completed session left an abandoned snapshot armed for the browser to beacon");
            Assert.GreaterOrEqual(_sink.ClearCount, 1);
        }

        // ------------------------------------------------------------- brief A8: pre-prompt raycast

        /// <summary>
        /// ResponsePanel ships saved OPEN (a CanvasGroup at its defaults). Between the trial screen
        /// becoming visible and the first Run()'s ClosePrompt() a tap lands on a live button nothing
        /// is listening to, and the patient gets the pressed-colour tint for a press that is not
        /// recorded.
        /// </summary>
        [UnityTest]
        public IEnumerator TheResponsePanelIsNeverLiveBetweenTheTrialScreenAppearingAndTheFirstPrompt()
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
    }
}
