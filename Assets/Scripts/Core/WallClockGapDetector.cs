using System;
using System.Globalization;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace OneBack.Core
{
    /// <summary>
    /// Detects that the player loop STOPPED, by noticing that the clock did not.
    ///
    /// WHY THIS EXISTS AT ALL. Spec 9.3 requires that a tab backgrounded mid-trial invalidates the
    /// in-flight trial, because otherwise the trial times out and is recorded as a 4-second "miss"
    /// the patient never had a chance at - a fabricated omission that lands in d-prime. The obvious
    /// implementation is to ask the browser, and the obvious implementations of THAT are both wrong:
    ///
    ///   - A callback from JavaScript into managed code (SendMessage) needs the player loop to be
    ///     running to deliver it, and needs a global unityInstance the template does not promise.
    ///   - Polling document.hidden from Update() can never see the hidden period, because while a
    ///     tab is hidden the browser stops requestAnimationFrame, so Update() does not run. By the
    ///     time it runs again document.hidden is already false.
    ///
    /// Both failure modes share one cause: the loop is suspended for precisely the interval being
    /// measured. This class turns that cause into the evidence. A monotonic clock keeps advancing
    /// while the loop is stopped, so the first tick after it resumes sees the entire absence as one
    /// delta - eight seconds between two consecutive frames of a game whose longest phase is budgeted
    /// at three.
    ///
    /// It needs no browser, no jslib and no template, which in this project is decisive: the WebGL
    /// build module is not installed, so nothing behind #if UNITY_WEBGL is compiled, and this is the
    /// only half of spec 9.3's blur handling that can be proven at all here.
    ///
    /// WHAT IT IS NOT. It cannot tell a hidden tab from a long GC pause, a shader compile or a
    /// laptop lid. That is acceptable in this direction only: the action taken on a detected gap is
    /// to THROW AWAY a trial, so a false positive costs one trial's data while a false negative
    /// fabricates a response the patient never made.
    ///
    /// WHERE THE BIAS ACTUALLY SITS, stated exactly rather than as a slogan. Two boundaries are not
    /// biased toward discarding, and pretending otherwise was the previous version of this comment:
    ///
    ///   - A delta of EXACTLY ThresholdMs keeps the trial (the comparison is delta > ThresholdMs).
    ///     Exact equality between two doubles read from a clock is measure-zero, so this is a
    ///     definition of the boundary rather than a behaviour anybody will meet.
    ///   - A NEGATIVE delta - a clock that ran backwards - is not reported as a gap, because
    ///     invalidating a trial on the strength of a negative duration is indefensible. That leaves a
    ///     real silent false negative for any non-monotonic source, so instead of hiding it the
    ///     backwards step is COUNTED and surfaced: see <see cref="BackwardsStepCount"/> and
    ///     <see cref="Diagnostics"/>. A source that goes backwards has stopped detecting blur, and
    ///     that fact is now visible in the record instead of being swallowed.
    ///
    /// THE CADENCE CONTRACT IS ENFORCED, NOT JUST DOCUMENTED. <see cref="Tick"/> means "once per
    /// frame". A caller that ticks once per TRIAL instead sees a delta of one whole trial - several
    /// seconds against a 1000 ms threshold - on every single trial, so all 20 scored trials are
    /// invalidated, spec 9.4's data_quality flips at >25% unusable, and the session yields nothing.
    /// Every test in this fixture drives Tick() in a tight loop, so nothing in a test run
    /// distinguishes "the loop stopped" from "the caller stopped calling". <see cref="GapCount"/>
    /// against <see cref="TickCount"/> does distinguish them: a real session cannot have the tab
    /// hidden across most of its frames. <see cref="CadenceLooksWrong"/> is that check, and
    /// <see cref="Diagnostics"/> is the sentence a caller or a log can print, so "20 trials
    /// unusable" arrives with the reason attached instead of looking like 20 blurs.
    ///
    /// It is also not the orchestration. Deciding what to do with a gap - invalidate, pause, resume
    /// from the next trial - is SessionController's job (Task 15), which should call
    /// TrialRunner.AbortTrial() and TrialRunner.InvalidateCurrentTrial() and never StopCoroutine.
    /// Task 15 is also the caller that must read <see cref="CadenceLooksWrong"/>.
    ///
    /// Pure C#, no UnityEngine, so it lives in Core and is tested in EditMode.
    /// </summary>
    public sealed class WallClockGapDetector
    {
        /// <summary>
        /// One second. Chosen against the timing table in spec 6.4: the longest single phase is the
        /// 5 s response window, but the longest interval between two consecutive player-loop ticks in
        /// a healthy session is one frame - so anything approaching a second already means the loop
        /// stalled. It is set well above plausible single-frame hitches (GC, a first-use shader
        /// compile, a texture upload on a tablet) because the cost of a false positive is a discarded
        /// trial, and low enough that a real backgrounding - which lasts as long as it takes a person
        /// to look at a notification - is never missed.
        ///
        /// THIS NUMBER IS PINNED BY TESTS THAT DO NOT MENTION IT. It was previously guarded by
        /// nothing: the test helper passed its own hardcoded 1000, the real-clock test passed 20, and
        /// the one test that named the constant compared it to a default-constructed instance's
        /// ThresholdMs - tautological in the constant's value. Changing it to ten minutes left the
        /// whole suite green while switching off the only provable half of spec 9.3's blur detection.
        /// It is now bracketed from both sides against numbers that come from somewhere else:
        ///
        ///   - UPPER BOUND, from TierConfig.ResponseTimeoutMs. A gap that starts inside a response
        ///     window has to be seen before that window closes and scores a fabricated omission, so
        ///     the threshold must be strictly less than the shortest response window of any tier.
        ///   - LOWER BOUND, from spec 5's stated frame-locked timing (RT resolution about 16 ms). A
        ///     threshold near frame time would call every hitch a blur. The floor is a stated safety
        ///     factor over that frame time, not a restatement of this constant.
        ///   - BEHAVIOUR, on the shipped default rather than a test's own: a 100 ms hitch must not be
        ///     a gap and a 3000 ms absence must be, both driven through the parameterless
        ///     constructor. See WallClockGapDetectorTests.
        /// </summary>
        public const double DefaultThresholdMs = 1000d;

        /// <summary>
        /// The smallest number of ticks after which <see cref="CadenceLooksWrong"/> is willing to
        /// draw a conclusion. Below this a run of gaps really can be a genuinely awful start (a boot
        /// frame, a shader compile, a patient who backgrounded the tab immediately), and calling that
        /// a caller bug would be the same overreach this check exists to catch.
        /// </summary>
        public const int MinTicksForCadenceVerdict = 5;

        /// <summary>
        /// Process-wide monotonic clock. Stopwatch, not DateTime.UtcNow: UtcNow steps backwards on
        /// an NTP correction or a manual clock change, and a backwards step is indistinguishable
        /// here from "no gap", so a corrected clock would silently switch blur detection off. In a
        /// WebGL player Stopwatch is backed by performance.now(), which keeps advancing while
        /// requestAnimationFrame is stopped - the property this whole class rests on.
        /// </summary>
        private static readonly Stopwatch Monotonic = Stopwatch.StartNew();

        private readonly Func<double> _nowMs;

        private double _lastTickMs;

        /// <summary>The gap threshold in milliseconds, so a caller can say what it rejected and why.</summary>
        public double ThresholdMs { get; }

        /// <summary>
        /// Latched: stays true from the tick that observed a gap until <see cref="ConsumeGap"/> or
        /// <see cref="Reset"/>. Latched rather than instantaneous so a caller that polls less often
        /// than every frame cannot miss the one tick that saw it.
        /// </summary>
        public bool GapObserved { get; private set; }

        /// <summary>Length of the most recently observed gap. -1 when none has been observed.</summary>
        public double LastGapMs { get; private set; } = -1d;

        /// <summary>How many gaps have been observed since the last <see cref="Reset"/>.</summary>
        public int GapCount { get; private set; }

        /// <summary>
        /// How many times <see cref="Tick"/> has been called since the last <see cref="Reset"/>.
        /// Exists so that "how many gaps" can be read against "out of how many chances", which is the
        /// only thing that separates a backgrounded tab from a caller with the wrong cadence.
        /// </summary>
        public long TickCount { get; private set; }

        /// <summary>
        /// How many times the injected clock ran BACKWARDS since the last <see cref="Reset"/>.
        /// A backwards step is not a gap and never invalidates a trial, but a source that does it has
        /// silently stopped being able to detect blur at all, so it is counted rather than swallowed.
        /// </summary>
        public int BackwardsStepCount { get; private set; }

        /// <summary>
        /// The most negative delta seen, or 0 when the clock has never gone backwards.
        /// </summary>
        public double WorstBackwardsStepMs { get; private set; }

        /// <summary>
        /// True when the ratio of observed gaps to ticks is too high to be a real session, which in
        /// practice means the caller is not calling <see cref="Tick"/> once per frame.
        ///
        /// A once-per-frame caller in a healthy session sits at 0 gaps in thousands of ticks. A
        /// once-per-TRIAL caller sits at one gap per tick, because one trial always takes longer than
        /// the threshold - and it would silently invalidate all 20 scored trials, flip spec 9.4's
        /// data_quality, and leave the session worth nothing. Anything over half of all ticks is not a
        /// patient glancing at notifications; it is the wrong call site.
        /// </summary>
        public bool CadenceLooksWrong =>
            TickCount >= MinTicksForCadenceVerdict && GapCount * 2L > TickCount;

        /// <summary>
        /// One line a caller or a log can print. This is what somebody staring at a session where
        /// every trial came back unusable now sees instead of nothing: the tick count, the gap count,
        /// the threshold that produced them, whether the cadence itself is the suspect, and whether
        /// the clock went backwards.
        /// </summary>
        public string Diagnostics =>
            "WallClockGapDetector: " + GapCount + " gap(s) in " + TickCount + " tick(s) at a " +
            ThresholdMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms threshold" +
            "; lastGapMs=" + LastGapMs.ToString("0.###", CultureInfo.InvariantCulture) +
            "; backwardsSteps=" + BackwardsStepCount +
            (BackwardsStepCount > 0
                ? " (worst " + WorstBackwardsStepMs.ToString("0.###", CultureInfo.InvariantCulture) +
                  " ms - the clock source is not monotonic, so blur detection is degraded)"
                : string.Empty) +
            (CadenceLooksWrong
                ? ". CADENCE LOOKS WRONG: more than half of all ticks reported a gap. Tick() is a " +
                  "once-per-FRAME call; a caller ticking once per trial produces exactly this and " +
                  "would invalidate every trial in the session. Check the call site before trusting " +
                  "these gaps."
                : string.Empty);

        /// <param name="monotonicMsSource">
        /// Injectable clock in milliseconds, for tests. Null uses the process-wide Stopwatch.
        /// </param>
        /// <param name="thresholdMs">Gaps strictly greater than this are reported.</param>
        public WallClockGapDetector(Func<double> monotonicMsSource = null,
                                    double thresholdMs = DefaultThresholdMs)
        {
            if (double.IsNaN(thresholdMs) || thresholdMs <= 0d)
                throw new ArgumentOutOfRangeException(
                    nameof(thresholdMs), thresholdMs,
                    "The gap threshold must be a positive number of milliseconds. Zero or less " +
                    "would report every frame as a backgrounded tab and invalidate the entire " +
                    "session's data.");

            _nowMs = monotonicMsSource ?? (() => Monotonic.Elapsed.TotalMilliseconds);
            ThresholdMs = thresholdMs;

            Reset();
        }

        /// <summary>
        /// Re-baselines from the clock and clears the latch. Call this around any pause the
        /// application KNOWS about - the clinician reading the instructions aloud, Task 15's own
        /// pause - so that a deliberate wait is not charged to the trial that follows it.
        ///
        /// Baselining happens here, in the constructor's call too, rather than on the first Tick:
        /// a baseline left at zero would make the first tick report the process's entire uptime as a
        /// blur and invalidate the first trial of every session.
        /// </summary>
        public void Reset()
        {
            _lastTickMs = _nowMs();
            GapObserved = false;
            LastGapMs = -1d;
            GapCount = 0;
            TickCount = 0;
            BackwardsStepCount = 0;
            WorstBackwardsStepMs = 0d;
        }

        /// <summary>
        /// Call ONCE PER FRAME. Returns true only on the tick that OBSERVED a gap, so a caller can
        /// act on the edge; <see cref="GapObserved"/> is the latched form for a caller that polls
        /// less often.
        ///
        /// Calling this once per TRIAL instead is the integration error this class is most likely to
        /// meet, and it destroys the whole session rather than one trial: every trial is longer than
        /// the threshold, so every trial reports a gap. It cannot be prevented from here - nothing
        /// distinguishes "the loop stopped" from "the caller stopped calling" at the moment of the
        /// call - but it is no longer invisible: see <see cref="CadenceLooksWrong"/> and
        /// <see cref="Diagnostics"/>.
        ///
        /// A negative delta - a clock that went backwards - is not a gap. It is a broken clock, and
        /// invalidating a trial on the strength of a negative duration would be worse than missing
        /// the blur. It is counted in <see cref="BackwardsStepCount"/> so that the resulting loss of
        /// detection is reported rather than silent.
        /// </summary>
        public bool Tick()
        {
            double now = _nowMs();
            double delta = now - _lastTickMs;
            _lastTickMs = now;

            TickCount++;

            if (delta < 0d)
            {
                BackwardsStepCount++;
                if (delta < WorstBackwardsStepMs) WorstBackwardsStepMs = delta;
                return false;
            }

            if (delta <= ThresholdMs) return false;

            GapObserved = true;
            LastGapMs = delta;
            GapCount++;
            return true;
        }

        /// <summary>
        /// Reads the latch and clears it, leaving the baseline alone. Deliberately the same idiom as
        /// the browser-side visibility latch (WebBridge.ConsumeHiddenLatch), so the caller polling
        /// both reads them the same way.
        /// </summary>
        public bool ConsumeGap()
        {
            bool observed = GapObserved;
            GapObserved = false;
            return observed;
        }
    }
}
