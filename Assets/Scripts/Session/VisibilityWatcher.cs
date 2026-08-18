using System;
using OneBack.Core;
using OneBack.Platform;
using UnityEngine;

namespace OneBack.Session
{
    /// <summary>
    /// Reports that the browser tab was HIDDEN, so spec 9.3's "tab backgrounded mid-trial" has a
    /// trigger. One component, one event, two independent detectors underneath it.
    ///
    /// <para>
    /// WHY NOT THE CALLBACK THE PLAN SPECIFIED. The implementation plan registers a JS
    /// <c>SendMessage</c> callback into a GameObject named "VisibilityWatcher". That cannot work, for
    /// two reasons that are both still true:
    /// </para>
    /// <list type="number">
    /// <item>It needs <c>unityInstance</c> to be a JS global. It is not - the shipped template binds
    /// it as an arrow-function parameter (<c>WebGLTemplates/Base/Default/index.html</c>:
    /// <c>}).then((unityInstance) =&gt; {</c>), scoped to that closure. The listener would have
    /// silently done nothing, forever.</item>
    /// <item>While a tab is hidden the browser stops <c>requestAnimationFrame</c>, so Unity's player
    /// loop is suspended: no Update, no coroutine continuation, no SendMessage delivery. ANY design
    /// that needs managed code to run DURING the hidden interval is dead on arrival.</item>
    /// </list>
    ///
    /// <para>
    /// WHAT REPLACES IT. Both detectors survive the suspension because neither of them needs to run
    /// during it:
    /// </para>
    /// <list type="bullet">
    /// <item><see cref="WebBridge.ConsumeHiddenLatch"/> - the jslib's <c>visibilitychange</c> listener
    /// sets a flag on <c>globalThis</c> while the page is still running; this reads and clears it on
    /// the first frame after the loop resumes. Precise about the CAUSE, but the JavaScript behind it
    /// is checked by no compiler and there is no WebGL build module here, so only its managed half
    /// and its editor seam are provable in this project.</item>
    /// <item><see cref="WallClockGapDetector"/> - a monotonic Stopwatch sampled once per frame. A
    /// frame-to-frame delta over the threshold means the loop stalled for longer than any healthy
    /// frame explains. It needs no browser, so it is the half the tests can actually exercise; it
    /// cannot tell a hidden tab from a very long stall, which is why the latch is kept too.</item>
    /// </list>
    ///
    /// <para>
    /// NEITHER DETECTOR SEES A VISIBLE-BUT-UNFOCUSED PAGE (a second window, split screen). That is
    /// recorded in WebBridge.ConsumeHiddenLatch and is a clinical question, not an implementation
    /// one. Unity's own OnApplicationFocus is deliberately NOT wired in as a third source: in the
    /// Editor and in batch mode it fires for reasons that have nothing to do with the patient, and a
    /// spurious focus event costs a discarded trial.
    /// </para>
    /// </summary>
    public sealed class VisibilityWatcher : MonoBehaviour
    {
        /// <summary>Fixed name so a hidden-tab episode can be traced to one object in a log.</summary>
        public const string ObjectName = "VisibilityWatcher";

        /// <summary>
        /// Raised with false when a hidden episode is OBSERVED, then immediately with true.
        ///
        /// Both edges land in the same frame on purpose: managed code cannot run while the tab is
        /// hidden, so by the time anything here notices, the tab is already visible again. Reporting
        /// only the "visible" edge would hand the listener no way to know a trial was lost; reporting
        /// only "hidden" would leave <see cref="IsVisible"/> stuck false forever.
        /// </summary>
        public event Action<bool> VisibilityChanged;

        public bool IsVisible { get; private set; } = true;

        /// <summary>How many hidden episodes have been observed since this object was created.</summary>
        public int HiddenEpisodeCount { get; private set; }

        /// <summary>
        /// Ticked once per Update. Counted here, next to the call, so a test can assert the CADENCE
        /// rather than trusting the comment - see <see cref="GapDetector"/> and brief A9.
        /// </summary>
        public long FrameTickCount { get; private set; }

        /// <summary>
        /// The wall-clock detector, exposed so the session controller can re-baseline it around
        /// pauses it knows about, and so a test can read its cadence verdict.
        /// </summary>
        public WallClockGapDetector GapDetector { get; private set; }

        private bool _cadenceReported;

        private void Awake()
        {
            gameObject.name = ObjectName;
            GapDetector = new WallClockGapDetector();

            // No-op outside a WebGL player. Idempotent on both sides.
            WebBridge.InstallHiddenLatch();
        }

        /// <summary>
        /// ONCE PER FRAME. <see cref="WallClockGapDetector.Tick"/> documents that contract, and
        /// breaking it does not cost one trial, it costs the session: every trial is longer than the
        /// 1000 ms threshold, so a once-per-trial caller reports a gap on every trial and invalidates
        /// all 20. The detector can now say so itself, and a verdict nobody prints is a verdict
        /// nobody has - so it is logged as an error the first time it turns true.
        /// </summary>
        private void Update()
        {
            FrameTickCount++;

            bool gap = GapDetector.Tick();
            bool latched = WebBridge.ConsumeHiddenLatch();

            if (GapDetector.CadenceLooksWrong && !_cadenceReported)
            {
                _cadenceReported = true;
                Debug.LogError("[OneBack] " + GapDetector.Diagnostics);
            }

            if (gap || latched)
            {
                // Clears the latched form so the next frame does not re-report the same episode.
                GapDetector.ConsumeGap();
                ReportHiddenEpisode();
            }
        }

        /// <summary>
        /// Re-baselines the wall-clock detector and drops anything currently latched.
        ///
        /// Called around a pause the application KNOWS about - a gate the patient has not cleared
        /// yet, the pause that follows a blur - so a deliberate wait is not charged to the trial that
        /// follows it. Without this, a clinician reading the instructions aloud for ten seconds would
        /// invalidate the first trial of every session.
        /// </summary>
        public void ReBaseline()
        {
            GapDetector.Reset();
            WebBridge.ConsumeHiddenLatch();
        }

        private void ReportHiddenEpisode()
        {
            HiddenEpisodeCount++;
            IsVisible = false;
            VisibilityChanged?.Invoke(false);
            IsVisible = true;
            VisibilityChanged?.Invoke(true);
        }

        /// <summary>Test hook: drives the same path an observed hidden episode would.</summary>
        public void SetForTests(bool visible)
        {
            if (visible == IsVisible) return;
            IsVisible = visible;
            VisibilityChanged?.Invoke(visible);
        }
    }
}
