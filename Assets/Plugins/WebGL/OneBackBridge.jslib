// OneBackBridge.jslib - the only JavaScript this instrument owns.
//
// READ THIS BEFORE EDITING. The WebGL build module IS now installed, so the C# side of every
// function below (Assets/Scripts/Platform/WebBridge.cs) is compiled by a real player build and its
// [DllImport("__Internal")] declarations are type-checked. THIS FILE STILL IS NOT. No compiler in
// this project reads JavaScript, so a rename here, a wrong parameter count, or a function that
// stopped existing is invisible to the C# compiler and shows up as a link-time or boot-time failure
// in a browser, months later, on a tablet, with a patient waiting. Three things stand in for that,
// and all three must stay green:
//
//   1. Assets/Tests/EditMode/WebBridgeContractTests.cs reads this file and WebBridge.cs as text and
//      asserts the exported names AND their arities AND whether each returns a value are the same on
//      both sides, in both directions.
//   2. node --check on this file. mergeInto and the Emscripten helpers are undefined identifiers
//      outside a build, but they are valid JavaScript SYNTAX, so a parse error here is a real typo.
//      (node refuses the .jslib extension; copy it to a .js first.)
//   3. A WebGL player build, which is what finally proves the managed half compiles at all.
//
// Keep every entry in the plain "Name: function () { }" form at one level of indentation. The
// contract test tracks brace depth to find the exported keys and refuses to guess at anything else.
//
// THE UTF-8 ALLOCATION IS WRITTEN OUT TWICE ON PURPOSE. Factoring it into a shared helper would mean
// a "$name" library symbol, which Emscripten's JS dead-code pass only keeps when it is named in a
// __deps annotation - a mechanism nothing in this project can test. Four duplicated lines beat an
// untestable dependency declaration in the boot path.

mergeInto(LibraryManager.library, {

  // Returns the page query string, including the leading question mark, as a NUL-terminated UTF-8
  // buffer. The managed side reads it with Marshal.PtrToStringUTF8, which names the encoding this
  // function writes instead of asking the runtime to guess one. PtrToStringAuto follows
  // Marshal.SystemDefaultCharSize, which is 2 (UTF-16) on the Windows Editor this project is
  // developed on and is a property of the IL2CPP/Emscripten class library - not the Editor's - in the
  // build that actually ships. Naming UTF-8 outright removes the question; see
  // BridgeStringMarshallingTests for what was and was not measured.
  //
  // THE BUFFER IS DELIBERATELY NEVER FREED. This is a one-shot allocation of a few dozen bytes made
  // once per page load, before the first trial. Freeing it would mean exporting a second function
  // purely to release it, which would add another uncompilable call path - and a use-after-free in
  // the boot path, in a browser, is a worse outcome than tens of bytes held for the lifetime of a
  // tab that is about to be closed anyway. Written down rather than left as an accident.
  OneBackGetQueryString: function () {
    var s = "";
    try {
      s = window.location.search || "";
    } catch (e) {
      s = "";
    }
    var size = lengthBytesUTF8(s) + 1;
    var buffer = _malloc(size);
    stringToUTF8(s, buffer, size);
    return buffer;
  },

  // SPEC 5's SECOND CONTEXT CHANNEL: "Patient context (patient_id, tier, lang) arrives as URL query
  // params, WITH A JS BRIDGE AS FALLBACK." Only the URL half existed, so a host page had no way to
  // hand the build a patient_id without putting it in the URL - which is exactly the deployment
  // privacy property on the open-items list, since browsers keep query strings in history and proxies
  // and servers log them. This is the fallback.
  //
  // HOW A HOST PAGE POPULATES IT. Set a single string, in the same query-string format as the URL,
  // BEFORE the Unity loader boots:
  //
  //     <script>
  //       window.oneBackPatientContext = "patient_id=HN-4471&tier=2&lang=th";
  //     </script>
  //     <script src="Build/webgl.loader.js"></script>
  //
  // A string rather than an object because it needs no new parsing anywhere: SessionContext already
  // reads exactly this format, with or without a leading '?'. The leading '?' is optional - the
  // managed side normalises it.
  //
  // THE URL STILL WINS when it names a usable patient_id, and the precedence rule is NOT here. It is
  // in OneBack.Core.SessionContext.FromPatientContext, which is pure C# and provable in EditMode; a
  // copy of the rule in JavaScript that no test can execute would be a second source of truth that
  // drifts. This function's whole job is to hand over the raw string.
  OneBackGetHostPageContext: function () {
    var s = "";
    try {
      if (typeof globalThis.oneBackPatientContext === "string") {
        s = globalThis.oneBackPatientContext;
      }
    } catch (e) {
      s = "";
    }
    var size = lengthBytesUTF8(s) + 1;
    var buffer = _malloc(size);
    stringToUTF8(s, buffer, size);
    return buffer;
  },

  // Best-effort delivery of the abandoned-session payload while the tab is closing (spec 9.3).
  // sendBeacon is the only transport the browser promises to still run at that point.
  //
  // THE CONTENT TYPE IS text/plain ON PURPOSE. The JSON media type is not a CORS-safelisted request
  // content type, so a cross-origin beacon carrying it requires a preflight - and a beacon fired
  // during unload cannot wait for one. The browser then discards the payload with no error and no
  // way to observe the loss, which is exactly the partial-but-labelled data spec 9.3 says must
  // arrive. text/plain is safelisted, needs no preflight, and the body is still JSON: a server that
  // parses the body rather than trusting the header reads it unchanged. The backend is not live yet
  // (spec 5) so the contract is not fixed; this must be confirmed against a real endpoint from a
  // real tablet on Task 16 device checklist.
  OneBackSendBeacon: function (urlPtr, jsonPtr) {
    try {
      var url = UTF8ToString(urlPtr);
      var body = UTF8ToString(jsonPtr);
      if (navigator && navigator.sendBeacon) {
        navigator.sendBeacon(url, new Blob([body], { type: 'text/plain;charset=UTF-8' }));
      }
    } catch (e) {
      // Unload path. Nothing useful can be done with an error here, and throwing would abort the
      // rest of the unload handlers.
    }
  },

  // SPEC 9.3's "Patient closes the tab" case, which had a transport and no trigger.
  //
  // WHY WebBridge.SendBeacon ALONE CANNOT SERVE THIS. Unity WebGL delivers no unload notification to
  // managed code - there is no OnApplicationQuit, no beforeunload hook, nothing - and by unload time
  // there is no managed execution left, so the payload cannot even be SERIALISED then, let alone sent.
  // This is the same argument as the visibility latch below (the player loop is dead exactly when you
  // need it), applied to the one case where it had not been.
  //
  // SO THE PAYLOAD IS STAGED IN ADVANCE. C# calls this after each trial with a payload describing the
  // session AS OF NOW; the listener registered here beacons whatever was staged last, WITH NO CALL
  // INTO MANAGED CODE. The cost of the design is that the abandoned record is at worst one trial
  // stale, which is exactly what spec 9.3 asks for: "Partial data beats none, clearly labelled as
  // partial." Task 14 owns what goes in the payload and Task 15 owns when it is refreshed; this is
  // the seam.
  //
  // pagehide, NOT beforeunload. beforeunload is unreliable on mobile Safari - the platform this
  // instrument targets - and does not fire at all for a tab the OS discards. pagehide fires on
  // navigation away and on entering the back/forward cache.
  //
  // A KNOWN GAP, deliberately not closed here: a tab that is hidden and then DISCARDED by the OS may
  // fire visibilitychange and never fire pagehide, so that abandonment is missed. Beaconing on every
  // visibilitychange-to-hidden would close it, at the cost of sending an "abandoned" record every time
  // the patient glances at a notification and then carries on - duplicate records for sessions that
  // did finish. Which risk the platform prefers is not this task's call; it needs a real endpoint to
  // decide against, so it goes on Task 16's device checklist.
  //
  // Fires ONCE: the staged payload is cleared as it is sent, so a pagehide followed by a restore from
  // the back/forward cache and a second pagehide cannot duplicate the record.
  OneBackStageAbandonPayload: function (urlPtr, jsonPtr) {
    try {
      globalThis.oneBackAbandonUrl = UTF8ToString(urlPtr);
      globalThis.oneBackAbandonJson = UTF8ToString(jsonPtr);

      if (globalThis.oneBackAbandonListenerInstalled) {
        return;
      }
      globalThis.oneBackAbandonListenerInstalled = true;

      window.addEventListener('pagehide', function () {
        try {
          var url = globalThis.oneBackAbandonUrl;
          var body = globalThis.oneBackAbandonJson;
          globalThis.oneBackAbandonUrl = "";
          globalThis.oneBackAbandonJson = "";

          if (!url || !body) {
            return;
          }
          if (navigator && navigator.sendBeacon) {
            // text/plain for the same CORS reason as OneBackSendBeacon above, and it matters more
            // here: this one always runs during unload, where a preflight is impossible.
            navigator.sendBeacon(url, new Blob([body], { type: 'text/plain;charset=UTF-8' }));
          }
        } catch (e) {
          // Unload path. Throwing would abort the remaining unload handlers and there is nothing
          // useful to do with the error.
        }
      });
    } catch (e) {
      // A host without window or addEventListener is not a host this instrument runs in. Failing
      // silently loses the abandoned-session record and nothing else; the session itself is fine.
    }
  },

  // Cancels the staged abandon payload. Task 15 calls this once the real end-of-session POST has
  // succeeded, so a completed session cannot also be reported as abandoned by a later pagehide.
  // Separate from staging an empty payload because "nothing to send" needs to be sayable without
  // pretending an empty JSON body is a record.
  OneBackClearAbandonPayload: function () {
    try {
      globalThis.oneBackAbandonUrl = "";
      globalThis.oneBackAbandonJson = "";
    } catch (e) {
      // Nothing to clear on a host that has no globalThis. See OneBackStageAbandonPayload.
    }
  },

  // 1 when this page is embedded (the CogniCare web app's iframe), 0 when it is the top-level page,
  // e.g. the standalone GitHub Pages demo. Decides whether the postMessage bridge is installed: with
  // no parent there is nobody to answer session:start.
  OneBackIsEmbedded: function () {
    try {
      return window.parent !== window ? 1 : 0;
    } catch (e) {
      return 1;
    }
  },

  // CogniCare postMessage bridge's version of the staged abandon payload. The game runs in an iframe
  // that is still alive at pagehide, so the staged session:end (already a complete bridge message,
  // status "abandoned") is simply posted to the parent window - no sendBeacon and no URL. Staged by
  // C# after each trial, posted at most once: the handler clears it as it sends, and C# clears it
  // when the real session:end goes out.
  OneBackStageHostAbandon: function (jsonPtr) {
    try {
      globalThis.oneBackHostAbandonJson = UTF8ToString(jsonPtr);

      if (globalThis.oneBackHostAbandonListenerInstalled) {
        return;
      }
      globalThis.oneBackHostAbandonListenerInstalled = true;

      window.addEventListener('pagehide', function () {
        try {
          var body = globalThis.oneBackHostAbandonJson;
          globalThis.oneBackHostAbandonJson = "";
          if (!body) {
            return;
          }
          window.parent.postMessage(JSON.parse(body), window.location.origin);
        } catch (e) {
          // Unload path: nothing useful to do, and throwing would abort the other unload handlers.
        }
      });
    } catch (e) {
      // No window or addEventListener: not a host this instrument runs in.
    }
  },

  OneBackClearHostAbandon: function () {
    try {
      globalThis.oneBackHostAbandonJson = "";
    } catch (e) {
      // Nothing to clear on a host that has no globalThis.
    }
  },

  // Installs a LATCH for spec 9.3 tab-backgrounded case. Idempotent, and cheap enough that the
  // managed side calls it again on every read rather than trusting a boot-order guarantee.
  //
  // WHY A LATCH AND NOT A CALLBACK, AND NOT A POLL. While a tab is hidden the browser stops
  // requestAnimationFrame, so Unity player loop is SUSPENDED: Update does not run, and no managed
  // code executes for the whole interval that is being detected.
  //
  //   - A callback that pushes a message into managed code through the loader instance cannot be
  //     delivered, because delivery needs the loop that is stopped - and it also needs a global
  //     unityInstance binding, which the Unity 6
  //     Default template is not known to provide; it resolves the instance into a local inside a
  //     then() callback. That is UNVERIFIED here because the template is not installed. A latch does
  //     not care either way, which is the point.
  //   - Polling document.hidden from Update can NEVER observe the hidden period, because by the time
  //     the loop resumes document.hidden is already false again.
  //
  // visibilitychange, by contrast, fires while the page is still running - on the way down. So the
  // flag is set before the loop stops, and it is still set when the loop resumes and the managed
  // side reads it. The latch is set only for the transition INTO hidden; becoming visible again is
  // not an event this instrument needs.
  OneBackInstallHiddenLatch: function () {
    try {
      if (globalThis.oneBackHiddenLatchInstalled) {
        return;
      }
      globalThis.oneBackHiddenLatchInstalled = true;
      globalThis.oneBackHiddenLatch = 0;
      document.addEventListener('visibilitychange', function () {
        if (document.hidden) {
          globalThis.oneBackHiddenLatch = 1;
        }
      });
    } catch (e) {
      // A browser without document or addEventListener is not a browser this instrument runs in.
      // Failing silently leaves the wall-clock gap detector as the sole blur detector, which still
      // works - see WallClockGapDetector.
    }
  },

  // Reads the latch and clears it. Returns 1 if the tab was hidden at any point since the last read,
  // otherwise 0. Consume-once on purpose: a sticky 1 would invalidate every remaining trial in the
  // session off a single glance at a notification.
  OneBackConsumeHiddenLatch: function () {
    try {
      var latched = globalThis.oneBackHiddenLatch ? 1 : 0;
      globalThis.oneBackHiddenLatch = 0;
      return latched;
    } catch (e) {
      return 0;
    }
  }

});
