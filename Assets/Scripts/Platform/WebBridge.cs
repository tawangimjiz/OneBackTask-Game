using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace OneBack.Platform
{
    /// <summary>
    /// The only place that talks to the browser. Everything is guarded so the game still runs in the
    /// Editor, where none of these functions exist.
    ///
    /// HALF OF THIS FILE IS NOT COMPILED IN THIS PROJECT. The WebGL build module is not installed
    /// (Editor/Data/PlaybackEngines contains only windowsstandalonesupport), so UNITY_WEBGL is never
    /// defined and every line inside the #if blocks below is skipped by the compiler entirely - no
    /// syntax check, no type check, no name resolution. A misspelled extern, a wrong signature or a
    /// call to a method that does not exist would sit here silently until somebody installs the
    /// module and builds. Treat it as unverified by construction.
    ///
    /// Do NOT "fix" that by adding UNITY_WEBGL to a scripting-define list. The code would then
    /// compile in the Editor and call __Internal functions that do not exist at runtime, turning a
    /// visible build-time gap into an invisible runtime crash.
    ///
    /// What guards it instead, and what must stay green:
    ///   - Assets/Tests/EditMode/WebBridgeContractTests.cs matches the extern names against the
    ///     exported names in Assets/Plugins/WebGL/OneBackBridge.jslib, in both directions, by reading
    ///     both files as text. Name drift here surfaces as "function not found" in a browser, months
    ///     later, on a tablet, in front of a patient; that test is the only thing in this project
    ///     that can see it.
    ///   - Assets/Tests/EditMode/BridgeStringMarshallingTests.cs proves Marshal.PtrToStringUTF8
    ///     exists in this project API profile and is the reader that round-trips Thai.
    ///   - Assets/Tests/PlayMode/WebBridgeEditorPathTests.cs covers the #else branches, which are
    ///     the ones every headless run and every Editor play session actually executes.
    ///
    /// PRIVACY NOTE, not a defect: patient_id arrives in the URL query string, and browsers keep
    /// query strings in history while proxies and servers routinely log them. Spec 5 chose query
    /// params deliberately - a compiled-in id would mean one build per patient - so this is a
    /// property of the deployment to be recorded on the open-items list, not something to be quietly
    /// changed here.
    /// </summary>
    public static class WebBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern IntPtr OneBackGetQueryString();
        [DllImport("__Internal")] private static extern void OneBackSendBeacon(string url, string json);
        [DllImport("__Internal")] private static extern void OneBackInstallHiddenLatch();
        [DllImport("__Internal")] private static extern int OneBackConsumeHiddenLatch();
#else
        /// <summary>
        /// Editor stand-in for the browser visibility latch. Exists ONLY outside a WebGL player, so
        /// a call to it from production code is a compile error in the shipped build rather than a
        /// silently faked blur in a real session - the same reasoning as
        /// TrialRunner.TimeScaleForTests.
        /// </summary>
        private static bool _editorHiddenLatch;

        /// <summary>
        /// Sets the Editor stand-in latch, so a test or an Editor session can exercise the
        /// invalidate-on-blur path without a browser. See the field above for why this cannot exist
        /// in a WebGL build.
        /// </summary>
        public static void SimulateTabHiddenForTesting() => _editorHiddenLatch = true;
#endif

        /// <summary>
        /// Editor-only stand-in for the URL. Set this to exercise different patients and tiers
        /// without building. Ignored in a real WebGL build.
        ///
        /// The default must boot a VALID session (a real patient_id and a real tier), or every Editor
        /// play session lands on the clinician-facing hard-fail screen and developers learn to click
        /// past it - which is how the one screen that must never be wrong stops being looked at.
        /// Asserted by WebBridgeEditorPathTests.
        /// </summary>
        public static string EditorQueryOverride { get; set; } =
            "?patient_id=editor-test-patient&tier=2&lang=th";

        /// <summary>
        /// The page query string, including the leading '?'. Never null: an absent query is the empty
        /// string, which SessionContext already treats as a missing patient_id.
        /// </summary>
        public static string GetQueryString()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // PtrToStringUTF8, not the platform-default "Auto" reader: the jslib writes UTF-8 via
            // stringToUTF8, and Auto is UTF-16 here. See BridgeStringMarshallingTests for evidence.
            // The buffer is deliberately not freed - see the comment on OneBackGetQueryString in the
            // jslib for why that is a decision and not an oversight.
            var ptr = OneBackGetQueryString();
            return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
#else
            return EditorQueryOverride;
#endif
        }

        /// <summary>
        /// Best-effort delivery of the abandoned-session payload while the tab is closing (spec 9.3).
        /// Fire-and-forget by nature: the browser gives no completion signal and the page is going
        /// away, so there is nothing to await and nothing to retry.
        /// </summary>
        public static void SendBeacon(string url, string json)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackSendBeacon(url ?? string.Empty, json ?? string.Empty);
#else
            Debug.Log($"[OneBack] SendBeacon (editor no-op) -> {url} ({json?.Length ?? 0} bytes)");
#endif
        }

        /// <summary>
        /// Arms the browser-side visibility latch. Call once at boot.
        ///
        /// This replaces the visibility CALLBACK the implementation plan specified, which could not
        /// work: while a tab is hidden the browser stops requestAnimationFrame, so Unity player loop
        /// is suspended and no callback into managed code can be delivered for the whole interval
        /// being detected. Polling document.hidden fails for the same reason from the other side - by
        /// the time the loop resumes it already reads false. Only a flag set by the visibilitychange
        /// event, which fires while the page is still running, survives the suspension. See the jslib.
        ///
        /// Idempotent on both sides, so calling it more than once is harmless.
        /// </summary>
        public static void InstallHiddenLatch()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackInstallHiddenLatch();
#endif
        }

        /// <summary>
        /// True if the tab was hidden at any point since the last read, and clears the latch.
        ///
        /// Consume-once: a sticky flag would invalidate every remaining trial in the session off one
        /// glance at a notification. Deciding what to do with a true - invalidate the in-flight trial,
        /// pause, resume from the next one (spec 9.3) - belongs to SessionController in Task 15, which
        /// should reach for TrialRunner.AbortTrial() and TrialRunner.InvalidateCurrentTrial(), never
        /// StopCoroutine.
        ///
        /// This is one of TWO independent blur detectors and it is the weaker one, because none of the
        /// code behind it can be compiled in this project. The other is
        /// OneBack.Core.WallClockGapDetector, which needs no browser at all and is fully tested.
        /// A caller should poll both.
        /// </summary>
        public static bool ConsumeHiddenLatch()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Re-arming on every read rather than trusting that InstallHiddenLatch() was reached
            // first: the install is a no-op after the first call, and the cost of a missed install is
            // that blur detection silently degrades to the wall-clock detector alone, which is
            // exactly the kind of failure nobody notices.
            OneBackInstallHiddenLatch();
            return OneBackConsumeHiddenLatch() != 0;
#else
            var latched = _editorHiddenLatch;
            _editorHiddenLatch = false;
            return latched;
#endif
        }
    }
}
