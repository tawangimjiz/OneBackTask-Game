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
    /// every reaction time in the session.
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
        private bool _trialInFlight;
        private bool _promptHasOpened;
        private int _prePromptTaps;

        /// <summary>True only while the prompt is open and a press would count as the response.</summary>
        public bool IsAwaitingResponse { get; private set; }

        /// <summary>
        /// Test hook: Time.frameCount when the prompt's UI state was set, and when the RT clock was
        /// started. Spec 6.5 requires the second to be strictly later than the first. -1 until a
        /// trial reaches the prompt.
        /// </summary>
        internal int PromptOpenedFrameForTests { get; private set; } = -1;

        internal int ClockStartedFrameForTests { get; private set; } = -1;

#if UNITY_INCLUDE_TESTS
        private float _timeScaleForTests = 1f;

        /// <summary>
        /// Test hook: scales every phase duration so a suite does not spend 9.5 s per trial. The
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
        /// Subscription is bind-scoped rather than trial-scoped deliberately. A trial-scoped
        /// subscribe/unsubscribe leaks a live handler whenever Run() is abandoned mid-flight (a
        /// StopCoroutine on tab-close, an exception), which is precisely the "press from trial 7
        /// lands in trial 8" failure. Trial isolation instead comes from the gates in
        /// SubmitAnswer: between trials IsAwaitingResponse is false, so a stray press cannot
        /// become anyone's answer. Rebinding detaches the previous targets first, so binding twice
        /// cannot double-count a single physical press.
        /// </summary>
        public void Bind(ScreenRefs refs, TierConfig cfg, CardView cardView)
        {
            DetachPressTargets();

            _refs = refs;
            _cfg = cfg;
            _cardView = cardView;

            AttachPressTargets();
        }

        public IEnumerator Run(TrialPlan plan, Action<TrialResult> onComplete)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (_cfg == null || _cardView == null)
                throw new InvalidOperationException(
                    "TrialRunner.Run() called before Bind(). Failing here rather than throwing a " +
                    "NullReferenceException three phases in, in front of a patient.");

            _submitted = Answer.None;
            _submittedElapsedMs = -1d;
            _invalidated = false;
            _promptHasOpened = false;
            _prePromptTaps = 0;
            _trialInFlight = true;
            IsAwaitingResponse = false;
            PromptOpenedFrameForTests = -1;
            ClockStartedFrameForTests = -1;

            // Stamped at the START of the trial, not after the response window closes. A field
            // called OccurredAt has to mean "when this trial happened"; stamping it at completion
            // would put it up to 9.5 s late on Tier 1 and make the audit trail's spacing a
            // function of how fast the patient answered.
            DateTime startedAt = DateTime.UtcNow;

            // The shipped scene saves ResponsePanel with a CanvasGroup at its defaults - alpha 1,
            // interactable, blocksRaycasts - so closing it is the first thing that happens, before
            // any card is on screen.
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
            // consecutive phases, and spec 6.4 times them separately. This makes the task compare
            // two REMEMBERED items rather than a seen item against a remembered one, which is a
            // harder and different construct from a standard n-back. Flagged for clinical sign-off
            // rather than settled here; do not change it on implementation judgement.
            _cardView.ShowBack();
            OpenPrompt();
            PromptOpenedFrameForTests = Time.frameCount;
            EnterPhase(PhasePrompt);

            // One frame. Unity renders frame N after every Update has run, and a coroutine that
            // yields null resumes in frame N+1 - so by here the prompt has painted at least once.
            // See the class comment for why this is not WaitForEndOfFrame.
            yield return null;

            _rtClock.Restart();
            ClockStartedFrameForTests = Time.frameCount;
            _promptHasOpened = true;
            IsAwaitingResponse = true;

            double timeoutMs = _cfg.ResponseTimeoutMs * (double)TimeScaleForTests;
            while (IsAwaitingResponse &&
                   _submitted == Answer.None &&
                   !_invalidated &&
                   _rtClock.Elapsed.TotalMilliseconds < timeoutMs)
            {
                yield return null;
            }

            _rtClock.Stop();
            IsAwaitingResponse = false;
            ClosePrompt();

            // -1 is the no-response sentinel. TrialResult.Classify tests Omission BEFORE
            // Anticipation precisely so this cannot be read as a sub-150ms guess (spec 6.6).
            int rtMs = _submitted == Answer.None
                ? -1
                : (int)Math.Round(_submittedElapsedMs / TimeScaleForTests);

            var result = new TrialResult(plan, _submitted, rtMs, _invalidated, _cfg.AnticipationMs)
            {
                OccurredAt = startedAt,
                PrePromptTapCount = _prePromptTaps
            };

            SetFeedback(Strings.FeedbackFor(result.Outcome), Strings.IconFor(result.Outcome));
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
        /// </summary>
        public void SubmitAnswer(Answer answer)
        {
            if (!IsAwaitingResponse)
            {
                if (_trialInFlight && !_promptHasOpened) _prePromptTaps++;
                return;
            }

            if (_submitted != Answer.None) return;

            // Read the clock HERE, at the press, not where the coroutine notices the flag.
            _submittedElapsedMs = _rtClock.Elapsed.TotalMilliseconds;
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

        private void SetFeedback(string text, string icon)
        {
            if (_refs == null) return;
            if (_refs.FeedbackText != null) _refs.FeedbackText.text = text ?? string.Empty;
            if (_refs.FeedbackIcon != null) _refs.FeedbackIcon.text = icon ?? string.Empty;
        }
    }
}
