using System;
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
    /// fabricates a response the patient never made. It is deliberately biased toward discarding.
    ///
    /// It is also not the orchestration. Deciding what to do with a gap - invalidate, pause, resume
    /// from the next trial - is SessionController's job (Task 15), which should call
    /// TrialRunner.AbortTrial() and TrialRunner.InvalidateCurrentTrial() and never StopCoroutine.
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
        /// </summary>
        public const double DefaultThresholdMs = 1000d;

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
        }

        /// <summary>
        /// Call once per frame. Returns true only on the tick that OBSERVED a gap, so a caller can
        /// act on the edge; <see cref="GapObserved"/> is the latched form for a caller that polls
        /// less often.
        ///
        /// A negative delta - a clock that went backwards - is not a gap. It is a broken clock, and
        /// invalidating a trial on the strength of a negative duration would be worse than missing
        /// the blur.
        /// </summary>
        public bool Tick()
        {
            double now = _nowMs();
            double delta = now - _lastTickMs;
            _lastTickMs = now;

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
