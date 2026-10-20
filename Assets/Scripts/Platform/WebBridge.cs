using System;
using System.Runtime.InteropServices;
using OneBack.Core;
using UnityEngine;

namespace OneBack.Platform
{
    /// <summary>
    /// The only place that talks to the browser. Everything is guarded so the game still runs in the
    /// Editor, where none of these functions exist.
    ///
    /// WHAT IS AND IS NOT VERIFIED, corrected now that the WebGL build module is installed. Until it
    /// was, UNITY_WEBGL was never defined in this project and every line inside the #if blocks below
    /// was skipped by the compiler entirely - no syntax check, no type check, no name resolution. That
    /// is no longer true: a WebGL player build compiles these declarations and their call sites, and
    /// the player assembly demonstrably contains the extern names while the Editor assembly does not.
    /// So the MANAGED half is type-checked.
    ///
    /// The JAVASCRIPT half still is not, and nothing in C# can check it. A rename, a changed parameter
    /// count or a deleted function in Assets/Plugins/WebGL/OneBackBridge.jslib produces a link-time or
    /// boot-time failure in a browser with no compiler anywhere in the chain to object.
    ///
    /// Do NOT add UNITY_WEBGL to a scripting-define list to "make it compile in the Editor". The code
    /// would then run in the Editor and call __Internal functions that do not exist there, turning a
    /// visible build-time gap into an invisible runtime crash. Build the player instead:
    /// OneBack.EditorTools.BuildWebGLPlayer.
    ///
    /// What guards the JavaScript boundary, and what must stay green:
    ///   - Assets/Tests/EditMode/WebBridgeContractTests.cs matches the extern names, their ARITIES and
    ///     whether each returns a value against the exported functions in the .jslib, in both
    ///     directions, by reading both files as text. It counts real call sites, not textual
    ///     occurrences - an earlier version was satisfied by the symbol appearing in a code comment.
    ///   - Assets/Tests/EditMode/BridgeStringMarshallingTests.cs establishes, on the EDITOR's runtime,
    ///     that Marshal.PtrToStringUTF8 exists in this project's API profile and round-trips Thai.
    ///     Read that file's own header for what its evidence does and does not cover.
    ///   - Assets/Tests/PlayMode/WebBridgeEditorPathTests.cs covers the #else branches, which are the
    ///     ones every headless run and every Editor play session actually executes.
    ///
    /// PRIVACY NOTE, not a defect: patient_id normally arrives in the URL query string, and browsers
    /// keep query strings in history while proxies and servers routinely log them. Spec 5 chose query
    /// params deliberately - a compiled-in id would mean one build per patient - so this is a property
    /// of the deployment to be recorded on the open-items list. Spec 5's second channel (see
    /// <see cref="GetHostPageContext"/>) does not have that property, which is one reason it is now
    /// actually offered rather than only promised.
    ///
    /// patient_id IS NOT LENGTH- OR CHARACTER-BOUNDED anywhere in this path; whatever the URL or the
    /// host page carries reaches the payload. See SessionContext for why no policy was invented here.
    /// </summary>
    public static class WebBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern IntPtr OneBackGetQueryString();
        [DllImport("__Internal")] private static extern IntPtr OneBackGetHostPageContext();
        [DllImport("__Internal")] private static extern void OneBackSendBeacon(string url, string json);
        [DllImport("__Internal")] private static extern void OneBackStageAbandonPayload(string url, string json);
        [DllImport("__Internal")] private static extern void OneBackClearAbandonPayload();
        [DllImport("__Internal")] private static extern void OneBackStageHostAbandon(string json);
        [DllImport("__Internal")] private static extern int OneBackIsEmbedded();
        [DllImport("__Internal")] private static extern void OneBackClearHostAbandon();
        [DllImport("__Internal")] private static extern void OneBackInstallHiddenLatch();
        [DllImport("__Internal")] private static extern int OneBackConsumeHiddenLatch();
#else
        /// <summary>
        /// Editor stand-in for the browser visibility latch. Exists ONLY outside a WebGL player, so
        /// a call to it from production code is a compile error in the shipped build rather than a
        /// silently faked hide in a real session - the same reasoning as
        /// TrialRunner.TimeScaleForTests.
        /// </summary>
        private static bool _editorHiddenLatch;

        private static string _editorStagedAbandonUrl = string.Empty;
        private static string _editorStagedAbandonJson = string.Empty;

        /// <summary>
        /// Sets the Editor stand-in latch, so a test or an Editor session can exercise the
        /// invalidate-on-hidden path without a browser. See the field above for why this cannot exist
        /// in a WebGL build.
        /// </summary>
        public static void SimulateTabHiddenForTesting() => _editorHiddenLatch = true;

        /// <summary>
        /// What <see cref="StageAbandonPayload"/> most recently staged, so the Editor and PlayMode can
        /// see that the staging seam is actually being refreshed. In a WebGL build the staged payload
        /// lives in JavaScript, where only the pagehide handler ever reads it, so there is deliberately
        /// nothing to read from managed code there.
        /// </summary>
        public static string EditorStagedAbandonUrl => _editorStagedAbandonUrl;

        /// <summary>See <see cref="EditorStagedAbandonUrl"/>.</summary>
        public static string EditorStagedAbandonJson => _editorStagedAbandonJson;

        private static string _editorStagedHostAbandonJson = string.Empty;

        /// <summary>See <see cref="EditorStagedAbandonUrl"/>; this is the postMessage (CogniCare) counterpart.</summary>
        public static string EditorStagedHostAbandonJson => _editorStagedHostAbandonJson;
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
        /// Editor-only stand-in for the host page's context global (see
        /// <see cref="GetHostPageContext"/>). Ignored in a real WebGL build.
        ///
        /// Empty by default, unlike <see cref="EditorQueryOverride"/>: the URL is the primary channel
        /// and an Editor session that silently preferred a fallback would be testing the wrong path.
        /// </summary>
        public static string EditorHostPageContextOverride { get; set; } = string.Empty;

        /// <summary>
        /// The page query string, including the leading '?'. Never null: an absent query is the empty
        /// string, which SessionContext already treats as a missing patient_id.
        /// </summary>
        public static string GetQueryString()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // PtrToStringUTF8 names the encoding the jslib writes (stringToUTF8) instead of asking the
            // runtime to pick one. See BridgeStringMarshallingTests for exactly what was measured and
            // on which runtime - the short version is that PtrToStringAuto follows
            // Marshal.SystemDefaultCharSize, whose value here is a property of the IL2CPP/Emscripten
            // class library and was NOT measured, so it is an ambiguity rather than a known bug.
            // The buffer is deliberately not freed - see the comment on OneBackGetQueryString in the
            // jslib for why that is a decision and not an oversight.
            var ptr = OneBackGetQueryString();
            return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
#else
            return EditorQueryOverride ?? string.Empty;
#endif
        }

        /// <summary>
        /// Spec 5's second context channel: "Patient context (patient_id, tier, lang) arrives as URL
        /// query params, WITH A JS BRIDGE AS FALLBACK." This is that fallback, and until now it did not
        /// exist - a host page had no way to hand the build a patient_id without putting it in the URL.
        ///
        /// A HOST PAGE POPULATES IT by setting one string, in the same query-string format as the URL,
        /// before the Unity loader boots:
        ///
        /// <code>
        /// &lt;script&gt;window.oneBackPatientContext = "patient_id=HN-4471&amp;tier=2&amp;lang=th";&lt;/script&gt;
        /// &lt;script src="Build/webgl.loader.js"&gt;&lt;/script&gt;
        /// </code>
        ///
        /// The leading '?' is optional. Never null: an absent or non-string global is the empty string.
        ///
        /// This method does not decide anything. The precedence rule between the two channels lives in
        /// OneBack.Core.SessionContext.FromPatientContext, which is pure C# and proven in EditMode -
        /// see <see cref="BuildSessionContext"/>.
        /// </summary>
        public static string GetHostPageContext()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var ptr = OneBackGetHostPageContext();
            return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
#else
            return EditorHostPageContextOverride ?? string.Empty;
#endif
        }

        /// <summary>
        /// The whole of spec 5's context injection in one call: read both channels, apply the
        /// documented precedence, hand back a context that records which channel won.
        ///
        /// This is what a boot path should call. Calling <see cref="GetQueryString"/> alone silently
        /// drops the fallback, which is how "with a JS bridge as fallback" stayed unimplemented for
        /// three tasks.
        /// </summary>
        public static SessionContext BuildSessionContext(Func<int> seedSource = null) =>
            SessionContext.FromPatientContext(GetQueryString(), GetHostPageContext(), seedSource);

        /// <summary>
        /// Best-effort delivery of a payload the application decided to send NOW, from managed code.
        /// Fire-and-forget by nature: the browser gives no completion signal, so there is nothing to
        /// await and nothing to retry.
        ///
        /// THIS CANNOT SERVE SPEC 9.3's ABANDONED SESSION and must not be reached for there. Unity
        /// WebGL delivers no unload notification to managed code, and by unload time no managed code is
        /// executing, so the payload cannot even be serialised at that point - the same argument that
        /// rules out a visibility callback, applied to unload. Use <see cref="StageAbandonPayload"/>.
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
        /// Spec 9.3's "Patient closes the tab", which had a transport and no trigger.
        ///
        /// Hands the browser a payload to beacon IF the page goes away, and returns immediately. A
        /// jslib-registered pagehide handler sends whatever was staged last with NO call into managed
        /// code, which is the only shape that can work: there is no managed execution at unload time to
        /// build a payload with. The record is therefore at worst one refresh stale, which is exactly
        /// spec 9.3's "Partial data beats none, clearly labelled as partial" - the "clearly labelled"
        /// half is the payload's job (Task 14), and refreshing this after each trial is Task 15's.
        ///
        /// pagehide rather than beforeunload, which is unreliable on mobile Safari. A tab the OS
        /// discards while hidden may fire neither; that gap is written up in the jslib and belongs on
        /// Task 16's device checklist.
        ///
        /// Call <see cref="ClearAbandonPayload"/> once the session's real end-of-session send has
        /// succeeded, or a completed session can also be reported as abandoned.
        /// </summary>
        public static void StageAbandonPayload(string url, string json)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackStageAbandonPayload(url ?? string.Empty, json ?? string.Empty);
#else
            _editorStagedAbandonUrl = url ?? string.Empty;
            _editorStagedAbandonJson = json ?? string.Empty;
#endif
        }

        /// <summary>
        /// Discards the staged abandon payload, so a session that finished and sent its real record
        /// cannot also be beaconed as abandoned by a later pagehide.
        /// </summary>
        public static void ClearAbandonPayload()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackClearAbandonPayload();
#else
            _editorStagedAbandonUrl = string.Empty;
            _editorStagedAbandonJson = string.Empty;
#endif
        }

        /// <summary>
        /// True when the page is inside another page's iframe (the CogniCare web app). False for a
        /// top-level page - the standalone demo - and always false outside a WebGL player.
        /// </summary>
        public static bool IsEmbedded()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return OneBackIsEmbedded() != 0;
#else
            return false;
#endif
        }

        /// <summary>
        /// CogniCare bridge counterpart of <see cref="StageAbandonPayload"/>: hands the browser a
        /// complete session:end message (status "abandoned") that the pagehide handler posts to the
        /// parent window if the page goes away. The iframe is still alive at pagehide, so a plain
        /// postMessage works - no sendBeacon, no URL. The handler sends it at most once and clears it.
        /// </summary>
        public static void StageHostAbandon(string json)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackStageHostAbandon(json ?? string.Empty);
#else
            _editorStagedHostAbandonJson = json ?? string.Empty;
#endif
        }

        /// <summary>Disarms <see cref="StageHostAbandon"/> once the real session:end has been sent.</summary>
        public static void ClearHostAbandon()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackClearHostAbandon();
#else
            _editorStagedHostAbandonJson = string.Empty;
#endif
        }

        /// <summary>
        /// Arms the browser-side visibility latch. Call once at boot.
        ///
        /// This replaces the visibility CALLBACK the implementation plan specified, which could not
        /// work: while a tab is hidden the browser stops requestAnimationFrame, so Unity's player loop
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
        /// True if the tab was HIDDEN at any point since the last read, and clears the latch.
        ///
        /// HIDDEN, NOT UNFOCUSED, and the difference is not pedantry. This file used to call the
        /// mechanism "invalidate-on-blur" and spec 9.4 calls it "focus-loss", but the latch fires only
        /// on document.hidden. A page that loses FOCUS while remaining VISIBLE - a second window, split
        /// screen, a notification shade that does not cover the tab - fires 'blur' and not
        /// 'visibilitychange', so this latch does not see it; and because requestAnimationFrame keeps
        /// running in that state there is no wall-clock gap either, so WallClockGapDetector does not
        /// see it. NEITHER DETECTOR SEES A VISIBLE-BUT-UNFOCUSED PAGE. Whether a patient who is looking
        /// somewhere else while the card is still on screen invalidates the trial is a clinical
        /// question, not an implementation one; it is flagged for the open-items list rather than
        /// answered by widening scope here. The names in this file now describe what the code does.
        ///
        /// Consume-once: a sticky flag would invalidate every remaining trial in the session off one
        /// glance at a notification. Deciding what to do with a true - invalidate the in-flight trial,
        /// pause, resume from the next one (spec 9.3) - belongs to SessionController in Task 15, which
        /// should reach for TrialRunner.AbortTrial() and TrialRunner.InvalidateCurrentTrial(), never
        /// StopCoroutine.
        ///
        /// This is one of TWO independent hidden-tab detectors and it is the weaker one, because the
        /// JavaScript behind it is checked by no compiler. The other is
        /// OneBack.Core.WallClockGapDetector, which needs no browser at all and is fully tested.
        /// A caller should poll both.
        /// </summary>
        public static bool ConsumeHiddenLatch()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Re-arming on every read rather than trusting that InstallHiddenLatch() was reached
            // first: the install is a no-op after the first call, and the cost of a missed install is
            // that hidden-tab detection silently degrades to the wall-clock detector alone, which is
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
