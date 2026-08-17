// OneBackBridge.jslib - the only JavaScript this instrument owns.
//
// READ THIS BEFORE EDITING. The WebGL build module is not installed in this project, so
// UNITY_WEBGL is never defined and the C# side of every function below (Assets/Scripts/Platform/
// WebBridge.cs) is NOT COMPILED - no syntax check, no type check, no name resolution. Nothing in a
// normal test run can see a rename, a typo in a signature, or a function that stopped existing.
// Two things stand in for that, and both must stay green:
//
//   1. Assets/Tests/EditMode/WebBridgeContractTests.cs reads this file and WebBridge.cs as text and
//      asserts the exported names and the [DllImport("__Internal")] extern names are the same set,
//      in both directions.
//   2. node --check on this file. mergeInto and the Emscripten helpers are undefined identifiers
//      outside a build, but they are valid JavaScript SYNTAX, so a parse error here is a real typo.
//
// Keep every entry in the plain "Name: function () { }" form at one level of indentation. The
// contract test tracks brace depth to find the exported keys and refuses to guess at anything else.

mergeInto(LibraryManager.library, {

  // Returns the page query string, including the leading question mark, as a NUL-terminated UTF-8
  // buffer. The managed side reads it with Marshal.PtrToStringUTF8 - NOT PtrToStringAuto, which is
  // UTF-16 on the platforms this project is developed on and would mangle a Thai patient_id.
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
