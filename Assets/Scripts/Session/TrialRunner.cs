using System;
using System.Collections;
using OneBack.Core;
using OneBack.Presentation;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace OneBack.Session
{
    /// <summary>
    /// Runs exactly one trial: present, prompt, capture, feedback. Everything the instrument
    /// reports is arithmetic on what this class measures, so the comments below are load-bearing.
    ///
    /// ONE TRIAL AT A TIME. Run() refuses to start while a trial is in flight. Two concurrent
    /// Run() coroutines on one runner share _submitted and _rtClock, so a SINGLE physical press is
    /// read by both of them and becomes two TrialResults - a Hit on one plan and a False Alarm on
    /// the other, both of which count toward d-prime. That is fabricated clinical data from one
    /// finger movement, so it throws rather than returning quietly: a silent no-op would leave the
    /// caller believing a trial ran.
    ///
    /// THE BLANK GAP (spec 6.1). Tier 1 re-shows the reference card, then the card BACK, then the
    /// probe. Without the blank, a match trial shows the same sprite twice in a row and the screen
    /// never changes - the patient can answer YES off a visual non-event without using memory at
    /// all, and d-prime then measures change detection instead of working memory.
    ///
    /// REACTION TIME (spec 6.5). Stopwatch, never Time.time: Time.time is frame-quantised and
    /// stops with Time.timeScale. The clock starts one full frame AFTER the prompt's UI state is
    /// set, because Unity renders a frame only once every Update has run - so the frame in which
    /// OpenPrompt() mutates the CanvasGroup is the frame the prompt first paints, and a clock
    /// started in that same frame is already running before the patient could have seen anything.
    /// A single "yield return null" is what advances past it; WaitForEndOfFrame is NOT used because
    /// Unity's test framework refuses to evoke it under -batchmode ("UnityTest yielded
    /// WaitForEndOfFrame, which is not evoked in batchmode"), which would leave the one requirement
    /// the whole instrument rests on permanently untested. PromptOpenedFrameForTests and
    /// ClockStartedFrameForTests exist so a test can assert the frame gap is really there.
    ///
    /// The elapsed time is read inside SubmitAnswer, at the instant the press is handled - NOT
    /// where the coroutine notices the flag, which would add up to a frame of polling latency to
    /// every reaction time in the session. That is one frame: ~0.4 ms headless but ~16.7 ms at
    /// 60 Hz in a browser, so no RT-magnitude assertion made in batch mode can ever catch its
    /// regression. SubmittedElapsedMsForTests and ElapsedUsedForTheResultMsForTests exist so the
    /// guard can be structural instead - a test can assert that the number reaching TrialResult IS
    /// the number captured at the press, with no tolerance in it anywhere.
    ///
    /// THE FRAME THE PANEL GOES LIVE. OpenPrompt() makes the response panel raycast-live in frame
    /// N, but the RT clock only starts in frame N+1. EventSystem is a MonoBehaviour, so input is
    /// dispatched in ScriptRunBehaviourUpdate, BEFORE coroutine continuations in the same frame -
    /// which means frame N+1 is the earliest frame a press can arrive and a gate keyed on
    /// IsAwaitingResponse would still be shut when it did. That press would then be no response at
    /// all: the window stays open, the patient taps again, and the trial reports the SECOND tap as
    /// a clean reaction time, hiding exactly the impulsivity spec 6.6's Anticipation bucket exists
    /// to catch. So the gate is _pressWindow, which opens in the same synchronous block that makes
    /// the panel live, and a press that beats the clock is recorded as elapsed 0 - which Classify
    /// buckets as an Anticipation, since 0 &lt; 150.
    ///
    /// WHICH GESTURE EDGE. Responses arrive through PressOnsetTarget.Pressed (pointer-DOWN), never
    /// Button.onClick (pointer-UP, and only if the release lands back on the target). onClick would
    /// fold press duration - a motor variable - into every RT, and would record a finger that slid
    /// off the target as an omission the patient never committed. See PressOnsetTarget.
    /// </summary>
    public sealed class TrialRunner : MonoBehaviour
    {
        internal const string PhaseReference = "reference";
        internal const string PhaseBlank = "blank";
        internal const string PhaseProbe = "probe";
        internal const string PhasePrompt = "prompt";
        internal const string PhaseFeedback = "feedback";

        /// <summary>
        /// Where a press lands. Three states rather than a bool, because both edges matter:
        /// BeforePrompt presses are counted but are not the response, Open presses ARE the
        /// response, and Closed presses cannot retro-fit an answer onto a trial whose result has
        /// already been built.
        /// </summary>
        private enum PressWindow { BeforePrompt, Open, Closed }

        private ScreenRefs _refs;
        private TierConfig _cfg;
        private CardView _cardView;

        // The two press seams this runner is currently attached to. Held rather than re-read from
        // _refs so a rebind detaches from the OLD targets: a handler that outlives its ScreenRefs
        // is how a press from one trial lands in another one's result.
        private PressOnsetTarget _attachedYes;
        private PressOnsetTarget _attachedNo;

        private readonly Stopwatch _rtClock = new Stopwatch();
        private Answer _submitted = Answer.None;
        private double _submittedElapsedMs = -1d;
        private bool _invalidated;
        private bool _invalidateNext;
        private bool _trialInFlight;

        /// <summary>
        /// Frame on which the response-window polling loop last ran. -1 when no window is open.
        /// Read by the Update() watchdog; see AbandonIfNoLongerDriven.
        /// </summary>
        private int _lastResponseTickFrame = -1;
        private PressWindow _pressWindow = PressWindow.Closed;
        private int _prePromptTaps;

        /// <summary>
        /// True from the frame the RT clock starts until the response window closes.
        ///
        /// This is NOT the gate a press is tested against - see _pressWindow and the class comment.
        /// A press can legitimately land one frame before this goes true, and if it does the
        /// response window closes in the same frame it opened, so a caller must never treat "I
        /// never saw IsAwaitingResponse go true" as "the trial never reached the prompt".
        /// </summary>
        public bool IsAwaitingResponse { get; private set; }

        /// <summary>True while a Run() coroutine owns this runner. A second Run() is refused.</summary>
        public bool IsTrialInFlight => _trialInFlight;

        /// <summary>
        /// Test hook: Time.frameCount when the prompt's UI state was set, and when the RT clock was
        /// started. Spec 6.5 requires the second to be strictly later than the first. -1 until a
        /// trial reaches the prompt.
        /// </summary>
        internal int PromptOpenedFrameForTests { get; private set; } = -1;

        internal int ClockStartedFrameForTests { get; private set; } = -1;

        /// <summary>
        /// Test hooks for the reaction time's PROVENANCE, not its magnitude.
        ///
        /// SubmittedElapsedMsForTests is the elapsed reading taken inside SubmitAnswer, at the
        /// press. ElapsedUsedForTheResultMsForTests is the number that was actually divided by the
        /// time scale to produce TrialResult.ResponseTimeMs. They must be the same number, and a
        /// test asserts they are, because the alternative - reading the clock after the polling
        /// loop notices the flag - differs by exactly one frame and a frame is ~0.4 ms in batch
        /// mode against ~16.7 ms in a 60 Hz browser. A magnitude assertion tuned to the headless
        /// number cannot see the browser defect; an identity assertion sees it on any platform.
        ///
        /// Both are -1 until a press is recorded / a result is built.
        /// </summary>
        internal double SubmittedElapsedMsForTests => _submittedElapsedMs;

        internal double ElapsedUsedForTheResultMsForTests { get; private set; } = -1d;

#if UNITY_INCLUDE_TESTS
        private float _timeScaleForTests = 1f;

        /// <summary>
        /// Test hook: scales every phase duration so a suite does not spend 29 s per trial. The
        /// reaction time is divided back out by the same factor, so reported RT stays in real
        /// milliseconds.
        ///
        /// GATED ON PURPOSE, THREE WAYS. A public setter here would silently multiply every
        /// reaction time in a session, and the numbers would stay plausible - no assertion anywhere
        /// downstream can detect a uniformly scaled RT. So: (1) it is internal, which puts it out
        /// of reach of every assembly except OneBack.Runtime.Tests (see
        /// Presentation/AssemblyInfo.cs); (2) it exists only under UNITY_INCLUDE_TESTS, so in a
        /// shipped WebGL player the symbol below is a const and ANY assignment - including one
        /// accidentally added to SessionController, which lives in this same assembly and would
        /// therefore defeat "internal" on its own - is a compile error at build time; (3) values
        /// <= 0 are refused, because a zero scale divides RT by zero.
        ///
        /// Note for anyone writing assertions against it: RT is real elapsed time divided by the
        /// scale, so a scale of 0.05 amplifies frame noise 20x - one 16 ms frame becomes 320 ms of
        /// reported RT. Tolerances have to be derived from that, not guessed tight.
        /// </summary>
        internal float TimeScaleForTests
        {
            get => _timeScaleForTests;
            set
            {
                if (value <= 0f || float.IsNaN(value))
                    throw new ArgumentOutOfRangeException(
                        nameof(value), value,
                        "TimeScaleForTests must be > 0. Reaction time is divided by it.");
                _timeScaleForTests = value;
            }
        }
#else
        /// <summary>
        /// Production build: the RT scaler does not exist as a variable. See the UNITY_INCLUDE_TESTS
        /// branch of this file for why it is a compile-time const here rather than a settable
        /// property.
        /// </summary>
        private const float TimeScaleForTests = 1f;
#endif

        /// <summary>Test hook: fires as each phase takes effect. Null in production.</summary>
        internal Action<string> OnPhaseChangedForTests { get; set; }

        /// <summary>
        /// Wires the runner to the scene and subscribes the response seams.
        ///
        /// EVERY SEAM IS REQUIRED, LOUDLY. A null YesPress does not degrade gracefully: Bind would
        /// succeed, NO would work, and YES would simply be unreachable - so every target trial in
        /// the session becomes a Miss or an Omission, the hit rate collapses and d-prime is
        /// destroyed, with no exception, no log line and a green test suite. The same is true of a
        /// null card Image: the patient sees no card and answers nothing they were shown. Run()
        /// already fails loudly for a missing config; these deserve the same standard.
        ///
        /// Subscription is bind-scoped rather than trial-scoped deliberately. A trial-scoped
        /// subscribe/unsubscribe leaks a live handler whenever Run() is abandoned mid-flight (a
        /// StopCoroutine on tab-close, an exception), which is precisely the "press from trial 7
        /// lands in trial 8" failure. Trial isolation comes from two things, and NEITHER of them is
        /// "IsAwaitingResponse is false between trials" - an earlier version of this comment claimed
        /// that and it was wrong, because an abandoned coroutine used to leave that flag true
        /// indefinitely: (1) every response field is reset in Run()'s prologue, and (2) the response
        /// window is closed on every exit path - by Run()'s try/finally on normal completion and on a
        /// mid-coroutine exception, and by the Update() watchdog when the coroutine simply stops
        /// being driven. That second case is NOT covered by try/finally: Unity's StopCoroutine stops
        /// iterating without disposing the enumerator, so the finally block never runs. A previous
        /// version of this comment claimed it did, which was the second wrong mechanism named in this
        /// spot - see AbandonIfNoLongerDriven. Rebinding detaches the previous targets first, so
        /// binding twice cannot double-count a single physical press.
        /// </summary>
        public void Bind(ScreenRefs refs, TierConfig cfg, CardView cardView)
        {
            if (refs == null) throw new ArgumentNullException(nameof(refs));
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (cardView == null) throw new ArgumentNullException(nameof(cardView));

            if (refs.YesPress == null || refs.NoPress == null)
                throw new InvalidOperationException(
                    "TrialRunner.Bind(): ScreenRefs is missing a press-onset seam (YesPress=" +
                    (refs.YesPress == null ? "null" : "ok") + ", NoPress=" +
                    (refs.NoPress == null ? "null" : "ok") + "). Binding anyway would make that " +
                    "answer physically unreachable for the whole session - every target trial " +
                    "would become a Miss or an Omission and d-prime would be measuring the wiring, " +
                    "not the patient.");

            if (refs.CardImage == null)
                throw new InvalidOperationException(
                    "TrialRunner.Bind(): ScreenRefs.CardImage is null. Every phase would run to " +
                    "time with nothing on screen, and the patient would be answering about a card " +
                    "they were never shown.");

            DetachPressTargets();

            _refs = refs;
            _cfg = cfg;
            _cardView = cardView;

            AttachPressTargets();
        }

        /// <summary>
        /// Runs one trial. <paramref name="unlimitedResponseTime"/> - false by default, so every
        /// existing caller keeps today's timed response window unchanged - removes ONLY the
        /// response-window timeout below (spec 6.4/6.5's _cfg.ResponseTimeoutMs cutoff that would
        /// otherwise classify a slow answer as an Omission). It touches nothing else this class
        /// measures: the RT clock, SubmitAnswer, and Classify are all untouched, so a trial run this
        /// way still reports a real, accurately-timed reaction time for however long the patient
        /// actually took - it just never times out into an Omission on its own. Intended for
        /// practice trials only (SessionController passes practice's own flag through here), which
        /// are unscored, so removing the deadline there does not touch what the instrument measures.
        /// </summary>
        public IEnumerator Run(TrialPlan plan, Action<TrialResult> onComplete,
            bool unlimitedResponseTime = false)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (_cfg == null || _cardView == null)
                throw new InvalidOperationException(
                    "TrialRunner.Run() called before Bind(). Failing here rather than throwing a " +
                    "NullReferenceException three phases in, in front of a patient.");

            // One trial at a time. See the class comment: two concurrent Run() coroutines read one
            // physical press into two TrialResults, both of which feed d-prime.
            if (_trialInFlight)
                throw new InvalidOperationException(
                    $"TrialRunner.Run() called for trial {plan.SequenceNo} while a trial was " +
                    "already in flight. Both coroutines would share this runner's _submitted and " +
                    "_rtClock, so ONE press by the patient would be recorded as two responses " +
                    "with the same reaction time - a Hit on one plan and a False Alarm on the " +
                    "other, both counting toward d-prime. Refusing loudly rather than returning " +
                    "quietly, because a silent no-op would leave the caller believing a trial ran.");

            _submitted = Answer.None;
            _submittedElapsedMs = -1d;
            ElapsedUsedForTheResultMsForTests = -1d;
            // Normally false. The ONE thing that survives into a new trial is InvalidateNextTrial's
            // latch: see that method for why a trial can be void before its first card is drawn.
            _invalidated = _invalidateNext;
            _invalidateNext = false;
            _pressWindow = PressWindow.BeforePrompt;
            _prePromptTaps = 0;
            _trialInFlight = true;
            IsAwaitingResponse = false;
            PromptOpenedFrameForTests = -1;
            ClockStartedFrameForTests = -1;

            // Stamped at the START of the trial, not after the response window closes. A field
            // called OccurredAt has to mean "when this trial happened"; stamping it at completion
            // would put it up to 29 s late on Tier 1 and make the audit trail's spacing a
            // function of how fast the patient answered.
            DateTime startedAt = DateTime.UtcNow;

            // EVERY exit path closes the response window and stops the clock - not just the happy
            // one. A StopCoroutine on tab-close, or any exception thrown mid-coroutine, used to
            // leave IsAwaitingResponse true, the panel raycast-live and the clock running forever,
            // with no result ever built. The next Run() then also had to be refused by the
            // in-flight guard above, so an abandoned trial bricked the runner.
            try
            {
                // The shipped scene saves ResponsePanel with a CanvasGroup at its defaults - alpha
                // 1, interactable, blocksRaycasts - so closing it is the first thing that happens,
                // before any card is on screen.
                ClosePrompt();
                SetFeedback(null, null);

                if (_cfg.Presentation == PresentationMode.ReshowReference)
                {
                    _cardView.ShowCard(plan.ReferenceCardIndex);
                    EnterPhase(PhaseReference);
                    yield return Wait(_cfg.ReferenceMs);

                    // Load-bearing, not polish. See the class comment and spec 6.1.
                    _cardView.ShowBack();
                    EnterPhase(PhaseBlank);
                    yield return Wait(_cfg.BlankMs);
                }

                _cardView.ShowCard(plan.ProbeCardIndex);
                EnterPhase(PhaseProbe);
                yield return Wait(_cfg.ProbeMs);

                // The probe is HIDDEN for the response window: spec 6.1 lists probe and prompt as
                // consecutive phases, and spec 6.4 times them separately. This makes the task
                // compare two REMEMBERED items rather than a seen item against a remembered one,
                // which is a harder and different construct from a standard n-back. Flagged for
                // clinical sign-off rather than settled here; do not change it on implementation
                // judgement.
                _cardView.ShowBack();
                OpenPrompt();

                // The panel became raycast-live on the line above, so the gate opens on this one -
                // in the same frame, with no yield between them. Anything else leaves a frame in
                // which the patient can hit a live button, see the Button's pressed tint, and have
                // the runner refuse the press. See the class comment.
                _pressWindow = PressWindow.Open;
                PromptOpenedFrameForTests = Time.frameCount;
                EnterPhase(PhasePrompt);

                // One frame. Unity renders frame N after every Update has run, and a coroutine that
                // yields null resumes in frame N+1 - so by here the prompt has painted at least
                // once. See the class comment for why this is not WaitForEndOfFrame.
                yield return null;

                _rtClock.Restart();
                ClockStartedFrameForTests = Time.frameCount;
                IsAwaitingResponse = true;

                double timeoutMs = unlimitedResponseTime
                    ? double.PositiveInfinity
                    : _cfg.ResponseTimeoutMs * (double)TimeScaleForTests;
                while (IsAwaitingResponse &&
                       _submitted == Answer.None &&
                       !_invalidated &&
                       _rtClock.Elapsed.TotalMilliseconds < timeoutMs)
                {
                    // Heartbeat for the Update() watchdog. This loop is the only state in which the
                    // response panel is raycast-live, and it ticks every frame, so a stale stamp
                    // means the coroutine is no longer being driven. See AbandonIfNoLongerDriven.
                    _lastResponseTickFrame = Time.frameCount;
                    yield return null;
                }

                _rtClock.Stop();
                IsAwaitingResponse = false;
                _pressWindow = PressWindow.Closed;
                ClosePrompt();

                // -1 is the no-response sentinel. TrialResult.Classify tests Omission BEFORE
                // Anticipation precisely so this cannot be read as a sub-150ms guess (spec 6.6).
                //
                // The numerator is the elapsed captured AT THE PRESS. It is bound to a local, and
                // recorded, so a test can assert the number reaching TrialResult is that one and
                // not a fresh read of the clock taken here - a difference of exactly one frame,
                // which is invisible to any magnitude assertion made in batch mode.
                double elapsedForResult = _submittedElapsedMs;
                ElapsedUsedForTheResultMsForTests = elapsedForResult;

                int rtMs = _submitted == Answer.None
                    ? -1
                    : (int)Math.Round(elapsedForResult / TimeScaleForTests);

                var result = new TrialResult(plan, _submitted, rtMs, _invalidated, _cfg.AnticipationMs)
                {
                    OccurredAt = startedAt,
                    PrePromptTapCount = _prePromptTaps
                };

                SetFeedback(Strings.FeedbackFor(result.Outcome), Strings.IconFor(result.Outcome),
                            result.Outcome);
                Sfx.PlayForOutcome(result.Outcome);
                EnterPhase(PhaseFeedback);
                yield return Wait(_cfg.FeedbackMs);

                // Spec 6.1's trailing blank: the back is what fills the inter-trial gap, so the next
                // trial's first card arrives from a blank screen exactly like every other card does.
                SetFeedback(null, null);
                _cardView.ShowBack();
                yield return Wait(_cfg.InterTrialMs);

                _trialInFlight = false;
                onComplete?.Invoke(result);
            }
            finally
            {
                CloseResponseState();
            }
        }

        /// <summary>
        /// Puts the runner back in a state where no press can be recorded and no button is live.
        /// Deliberately does NOT invoke onComplete: a trial that did not finish must not hand back a
        /// result, or a trial the patient never completed enters the scored pool.
        /// </summary>
        private void CloseResponseState()
        {
            _rtClock.Stop();
            IsAwaitingResponse = false;
            _pressWindow = PressWindow.Closed;
            _trialInFlight = false;
            _lastResponseTickFrame = -1;
            ClosePrompt();
        }

        /// <summary>
        /// Abandons the trial in flight, closing the response window immediately. This is what a
        /// caller should use instead of StopCoroutine - see AbandonIfNoLongerDriven for why
        /// StopCoroutine alone is not enough. Safe to call when no trial is running.
        /// </summary>
        public void AbortTrial()
        {
            if (!_trialInFlight) return;
            CloseResponseState();
        }

        /// <summary>
        /// Watchdog for a Run() coroutine that stopped being driven without unwinding.
        ///
        /// Run() has a try/finally, and an EARLIER VERSION OF THIS CLASS COMMENT claimed that closed
        /// the window "on every exit path, including StopCoroutine". That is false, and
        /// AbandoningATrialClosesTheResponseWindowInsteadOfLeavingItArmed proved it: Unity's
        /// StopCoroutine stops iterating the enumerator WITHOUT disposing it, so the finally block
        /// never runs. (It does run on normal completion and on a mid-coroutine exception, which is
        /// why it stays.) Object destruction and StopAllCoroutines behave the same way.
        ///
        /// Left unhandled that is not cosmetic: IsAwaitingResponse stays true, the response panel
        /// stays raycast-live, the RT clock keeps running, and - since the in-flight guard refuses a
        /// second Run() - the runner is bricked for the rest of the session.
        ///
        /// The polling loop stamps _lastResponseTickFrame every frame, and Update() runs BEFORE
        /// coroutine continuations, so a healthy loop is always exactly one frame stale when checked
        /// here. Two or more means nothing is driving it. Detection therefore costs up to two frames
        /// (~33 ms at 60 Hz) - during which the panel is still live - so a caller that KNOWS it is
        /// abandoning a trial should call AbortTrial() and not rely on this. This is the safety net,
        /// not the mechanism.
        /// </summary>
        private void Update()
        {
            AbandonIfNoLongerDriven();
        }

        private void AbandonIfNoLongerDriven()
        {
            if (_pressWindow != PressWindow.Open) return;
            if (_lastResponseTickFrame < 0) return;
            if (Time.frameCount - _lastResponseTickFrame < 2) return;

            CloseResponseState();
        }

        /// <summary>
        /// Records a response. Driven by the press-onset seams, and by tests; never by
        /// Button.onClick.
        ///
        /// A press that arrives before the prompt opens is NOT the response - the patient cannot
        /// have read a prompt that is not on screen yet - but it is not thrown away either. An
        /// impulsive tap during the reference, blank or probe phase is exactly the behaviour spec
        /// 6.6's Anticipation bucket exists to catch, and as a discarded event it would be
        /// invisible: the patient taps early, nothing happens, the prompt opens, they tap again,
        /// and the trial records a clean normal reaction time. It is counted here and carried on
        /// the result so a later task can report it. A dropped observation cannot be recovered
        /// after the session; a recorded one can be ignored.
        ///
        /// A press that arrives once the panel is live but before the clock has started IS the
        /// response, recorded as elapsed 0 - which spec 6.6 classifies as an Anticipation, because
        /// nobody decides anything in under a frame. Refusing it instead would silently turn a real
        /// response into a non-response and let the patient's second tap be reported as their
        /// reaction time. See the class comment.
        /// </summary>
        public void SubmitAnswer(Answer answer)
        {
            if (_pressWindow == PressWindow.BeforePrompt)
            {
                if (_trialInFlight) _prePromptTaps++;
                return;
            }

            if (_pressWindow != PressWindow.Open) return;
            if (_submitted != Answer.None) return;

            // Read the clock HERE, at the press, not where the coroutine notices the flag. When the
            // press beat the clock's first frame, the honest elapsed is 0, not the previous trial's
            // leftover reading - Stopwatch keeps its value after Stop().
            _submittedElapsedMs = _rtClock.IsRunning ? _rtClock.Elapsed.TotalMilliseconds : 0d;
            _submitted = answer;
        }

        /// <summary>
        /// The tab lost visibility: the patient never saw this trial. Ends it as Invalidated
        /// rather than letting it time out into a Miss they had no chance at. See spec 9.3.
        ///
        /// Only meaningful while a trial is in flight; the flag is cleared at the top of Run(), so
        /// a blur during the inter-trial gap does not void the trial that follows it.
        /// </summary>
        public void InvalidateCurrentTrial() => _invalidated = true;

        /// <summary>
        /// Voids the NEXT trial before it starts, while still SHOWING it.
        ///
        /// This exists for the case InvalidateCurrentTrial cannot express: in SingleCard mode
        /// (tiers 2 and 3) the only card a trial puts on screen is its PROBE, which is the
        /// REFERENCE of the trial n later. So when a trial is voided because the tab was hidden,
        /// the patient never saw a card that a later trial will ask them to compare against - and
        /// that later trial is not a measurement of anything. See SessionController for the rule
        /// that decides how many trials that is.
        ///
        /// The trial still RUNS. It has to: skipping it would break the chain for every trial
        /// after it as well, because each trial's probe is the next reference. What it does not do
        /// is solicit a response - Run()'s response loop tests this flag - so the patient is shown
        /// the card, told the item is skipped (Strings.Skipped), and never graded on it.
        ///
        /// Consumed by the next Run() and cleared there, so it can never void two trials.
        /// </summary>
        public void InvalidateNextTrial() => _invalidateNext = true;

        private void OnDestroy() => DetachPressTargets();

        private void AttachPressTargets()
        {
            if (_refs == null) return;

            _attachedYes = _refs.YesPress;
            _attachedNo = _refs.NoPress;

            if (_attachedYes != null) _attachedYes.Pressed += OnPressOnset;
            if (_attachedNo != null) _attachedNo.Pressed += OnPressOnset;
        }

        private void DetachPressTargets()
        {
            if (_attachedYes != null) _attachedYes.Pressed -= OnPressOnset;
            if (_attachedNo != null) _attachedNo.Pressed -= OnPressOnset;

            _attachedYes = null;
            _attachedNo = null;
        }

        private void OnPressOnset(PressOnsetTarget target)
        {
            if (target == null) return;

            if (ReferenceEquals(target, _attachedYes)) SubmitAnswer(Answer.Yes);
            else if (ReferenceEquals(target, _attachedNo)) SubmitAnswer(Answer.No);

            // An unrecognised target is ignored rather than falling through to a default:
            // default(Answer) is Answer.Yes, so a fallback would fabricate a YES the patient
            // never gave.
        }

        private IEnumerator Wait(int milliseconds)
        {
            // Realtime, so phase durations cannot be bent by Time.timeScale.
            float seconds = milliseconds / 1000f * TimeScaleForTests;
            if (seconds <= 0f) yield break;
            yield return new WaitForSecondsRealtime(seconds);
        }

        /// <summary>
        /// Announces a phase AFTER its visual state has been applied, so "the blank phase began"
        /// and "the card back is on screen" are true at the same instant. Announcing first would
        /// mean a listener sampling at the leading edge reads the PREVIOUS phase's sprite.
        /// </summary>
        private void EnterPhase(string phase) => OnPhaseChangedForTests?.Invoke(phase);

        private void OpenPrompt()
        {
            if (_refs == null) return;

            if (_refs.PromptText != null) _refs.PromptText.text = Strings.Prompt(_cfg.NBack);

            if (_refs.ResponsePanel != null)
            {
                _refs.ResponsePanel.alpha = 1f;
                _refs.ResponsePanel.interactable = true;
                _refs.ResponsePanel.blocksRaycasts = true;
            }
        }

        private void ClosePrompt()
        {
            if (_refs == null) return;

            if (_refs.PromptText != null) _refs.PromptText.text = string.Empty;

            if (_refs.ResponsePanel != null)
            {
                _refs.ResponsePanel.alpha = 0f;
                _refs.ResponsePanel.interactable = false;
                _refs.ResponsePanel.blocksRaycasts = false;
            }
        }

        private void SetFeedback(string text, string icon, TrialOutcome? outcome = null)
        {
            if (_refs == null) return;
            if (_refs.FeedbackText != null) _refs.FeedbackText.text = text ?? string.Empty;

            // Correct/Wrong get the real tick/cross marks; the three outcomes FeedbackPalette
            // treats as neutral (Omission/Anticipation/Invalidated) keep FeedbackIcon's text
            // glyph (…, !, -) instead - see Strings.FeedbackFor's own comment on why none of
            // those three may read as a wrong answer.
            FeedbackKind kind = outcome.HasValue ? FeedbackPalette.KindFor(outcome.Value) : FeedbackKind.Neutral;
            bool showCheck = outcome.HasValue && kind == FeedbackKind.Correct;
            bool showCross = outcome.HasValue && kind == FeedbackKind.Wrong;
            bool showGlyph = outcome.HasValue && kind == FeedbackKind.Neutral;

            if (_refs.FeedbackIcon != null)
                _refs.FeedbackIcon.text = showGlyph ? (icon ?? string.Empty) : string.Empty;
            if (_refs.FeedbackCheckMark != null) _refs.FeedbackCheckMark.SetActive(showCheck);
            if (_refs.FeedbackCrossMark != null) _refs.FeedbackCrossMark.SetActive(showCross);

            // Badge colour is the THIRD cue spec 8.8 wants alongside the mark and the sentence -
            // only lit while an outcome is actually on screen, not during the null,null clears
            // that open/close every trial.
            if (_refs.FeedbackIconBadge != null)
            {
                _refs.FeedbackIconBadge.enabled = outcome.HasValue;
                if (outcome.HasValue) _refs.FeedbackIconBadge.color = FeedbackPalette.For(outcome.Value);
            }
        }
    }
}
