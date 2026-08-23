# One Back Task — Device Verification Checklist

Automated tests cannot cover these. Run the whole list on a real tablet before any
patient-facing release. Spec reference: `structure.md` section 9.4.

This file has two parts. The first is things to **look at**. The second — added by Task 16 — is
things nobody has **decided** yet. A checklist that only covers the first part hides the second,
and every item in it is a question a human must answer before a patient sees this instrument.

---

## Part 1 — Open decisions (read this part first)

These are not bugs. Each is a real trade-off this project made, and each needs a named person to
accept or reject it before release. "It works" is not the same question as "it is correct for a
patient."

- [ ] **Card size in landscape.** The card renders at ~34% of the shorter axis in landscape, not
      §8.2's 45%. Bounding it on both axes is what stopped it swallowing the practice badge and
      overlapping the prompt; portrait is untouched at 45.0%. Look at it on a tablet and accept or
      reject the landscape number.
- [ ] **The probe card is hidden during the response window.** This makes the task compare two
      *remembered* items rather than a seen item against a remembered one — a harder and
      different construct from a standard n-back. It is built exactly as the plan specified.
      Needs clinical sign-off, not an engineering fix.
- [ ] **A second tap inside the response window is silently discarded.** A response reversal (YES
      then immediately NO) is arguably a stronger signal of uncertainty than the pre-prompt taps
      that *are* recorded and flagged. Decide whether reversals should be captured.
- [ ] **Thai copy has never been reviewed by a native speaker or the clinical lead** — §8.7's
      draft, the twelve strings not traceable to it, and `Skipped` / `TooFast` added in Task 12's
      fix round.
- [ ] **The `√` mark for "correct"** was chosen because it is the tick-shaped glyph Sarabun ships,
      not because it reads as correct to an older Thai adult. Confirm with the clinical lead or
      swap it.
- [ ] **The offline-queue eviction ledger has no clinician-visible surface.** It logs at error
      severity to the browser console and counts durably, and that is all — nobody sees it unless
      they open devtools. Decide whether a lost-session count needs a real UI somewhere.
- [ ] **The platform must de-duplicate on `session_id`.** Not a preference — two independent
      routes now lead to the same record arriving twice (a POST whose response is lost; a total
      failure that both queues and beacons). This is a server-side requirement, not something the
      client can fix.
- [ ] **`patient_id` travels in the URL**, which browsers keep in history and proxies and server
      logs routinely record. §5 chose that deliberately; it is still a deployment property someone
      must own (e.g. does the clinic's reverse proxy log full URLs?).
- [ ] **Exception setting: `FullWithoutStacktrace` was chosen over `ExplicitlyThrownExceptionsOnly`**
      (see the Task 16 build report for the measured 304,211-byte / ~1.2% cost). The independent
      review rebuilt both ways on a different machine and got different absolute byte counts
      (~650-680KB higher on both settings) but the same ~1.2-1.3% relative difference — treat the
      exact byte figures here and in `BuildWebGLPlayer.cs` as illustrative of one build/machine, not
      as a reproducible constant; the relative conclusion is what's confirmed. This converts
      null-dereference and array-bounds crashes into reported failures instead of undefined
      behaviour, for a small size cost. If someone later finds this instrument's actual boot-time
      footprint too tight on the clinic's network, revisit this trade with real numbers, not by
      reverting silently.
- [ ] **Texture format for the target tablets is `ASTC_6x6`, unverified on real hardware.** This
      was recorded as a considered default, not a measured decision
      (`Assets/Editor/ImportCardSprites.cs`). ASTC is well supported on modern iOS (A8+) and most
      current Android tablets but is not universal. **This device pass must include opening the
      build on the actual target tablet model(s) and confirming every card renders — not black,
      not missing, not garbled.** If any device fails, the documented fallback is
      `TextureImporterFormat.ETC2_RGBA8` (broader, lower-quality coverage); `RGBA32`
      (uncompressed) is the last resort and reintroduces the ~56 MB-resident-deck memory problem
      the compressed formats exist to avoid.
- [ ] **WebGL template: kept as the built-in `APPLICATION:Default`.** No
      `Assets/WebGLTemplates` project template was created. This means there is no Unity-managed
      page that pre-populates `window.oneBackPatientContext` for you — a clinic that wants the JS
      host-page-context fallback (rather than the URL query-string channel) must set that global
      in their own wrapper HTML before the loader script runs. If a future deployment wants that
      built into the shipped `index.html` itself, a custom template is where it goes; none exists
      today.
- [ ] **A real browser could not be driven to full boot in this task's environment** (see Part 3).
      The HTTP delivery and decompression-fallback mechanism were confirmed working; the actual
      "does the game screen appear and does it read the patient context" step was NOT confirmed
      by this task. This must be the first thing checked on the device pass.
- [ ] **Product/company identity is unconfigured**: `PlayerSettings.productName` is `"Detection"`
      and `companyName` is `"DefaultCompany"` — Unity's defaults, never set for this project. Not
      a functional defect, but a clinical instrument shipping under placeholder branding (visible
      in the browser tab title and the build's footer) is worth a deliberate name before release.

---

## Part 2 — Setup

- [ ] Build served over HTTP (not `file://`), reachable from the tablet
- [ ] Opened as `?patient_id=<id>&tier=<1|2|3>`
- [ ] If the host does not set `Content-Encoding` headers, confirm the page still loads (Task 16
      confirmed the JS decompression fallback engages — see Part 3 — but never confirmed a full
      boot; a properly configured host should set the headers and can then turn
      `decompressionFallback` off)

## Layout — run in BOTH orientations

- [ ] Portrait: card fully visible, not cropped, not overlapping the buttons
- [ ] Landscape: same — and specifically judge the ~34%-of-shorter-axis card size from Part 1
- [ ] YES and NO are each at least a quarter of the screen width
- [ ] Both buttons are comfortably tappable with a thumb, one-handed
- [ ] Nothing is clipped by a browser chrome bar or a notch
- [ ] No horizontal page scroll at any point

## Thai typography

- [ ] Every screen renders Thai — no boxes, no missing glyphs
- [ ] Tone marks and upper vowels are NOT clipped by the line above
- [ ] No mid-word line breaks anywhere
- [ ] Text is legible at arm's length (the realistic viewing distance for a seated patient)
- [ ] The `√` correct-mark reads as "correct" to the patient population, not just to the developer

## Trial mechanics

- [ ] Tier 1: reference card, then card back, then probe — the card back gap is visible
- [ ] Tier 1: a MATCH trial does not simply leave the same image on screen
- [ ] Tier 2 and 3: only one card per trial
- [ ] YES/NO appear only after the card is hidden — confirm the probe card itself is hidden during
      the response window (Part 1: this is a deliberate, not-yet-signed-off design choice)
- [ ] Taps before the prompt do nothing
- [ ] A second tap after the first (a reversal) is discarded, not recorded — confirm this is the
      intended behaviour per Part 1
- [ ] Not answering produces "หมดเวลา" and the session continues

## Session flow

- [ ] Instructions → 4 practice trials → Ready → priming display → scored trials → Summary (the
      priming display is new since this checklist was first drafted — one beat for Tier 2, two for
      Tier 3 — confirm it does not read as an extra scored trial)
- [ ] Practice trials show the แบบฝึกหัด badge; scored trials do not
- [ ] Practice coaching never mentions lures or the sequence structure
- [ ] The counter reads ข้อ 1 / 20 … ข้อ 20 / 20 during the scored block

## Interruption handling

- [ ] Switch tabs mid-trial, return: that trial is skipped, the session continues
- [ ] Lock the tablet mid-trial, unlock: same
- [ ] The skipped trial does not appear as a wrong answer in the summary
- [ ] A page that loses FOCUS while remaining VISIBLE (split screen, a notification shade that
      does not cover the tab) is NOT caught by either detector — this is a known gap, not
      something to debug further; just confirm it does not silently corrupt scoring

## Telemetry

- [ ] With the network on: payload posts once at session end
- [ ] With the network off: session completes normally and the summary still appears
- [ ] Reconnect and reload: the queued session flushes
- [ ] Close the tab mid-session: an `abandoned` payload arrives (check server logs)
- [ ] Confirm the server de-duplicates on `session_id` (Part 1 — this is a server requirement, not
      something the client build can guarantee)

## Failure modes

- [ ] Open with no `patient_id`: the error screen appears and no trials run
- [ ] Open with `tier=99`: the session runs at tier 1 and `tier_defaulted` is set

## Performance

- [ ] First load completes in a reasonable time on the clinic's actual connection
- [ ] No visible stutter between trials
- [ ] Reaction times in telemetry look plausible (typically 400–1500ms), not clamped or zero
- [ ] Every card texture renders correctly on the actual target tablet model (Part 1 — ASTC_6x6 is
      unverified on real hardware; try `TextureImporterFormat.ETC2_RGBA8` if any card is black,
      missing, or garbled)

---

## Part 3 — What Task 16 actually verified, and what it did not

Written so the next person does not have to guess what "checked" meant here.

**Verified, with evidence:**
- The build serves over plain HTTP with no `Content-Encoding` header (confirmed with `curl -I`
  against a real `python -m http.server` instance — no `Content-Encoding` in the response).
- With that server, a real (headless) browser's own console printed Unity's built-in diagnostic:
  *"You can reduce startup time if you configure your web server to add 'Content-Encoding: gzip'
  response header when serving [file]"* for the framework, wasm, and data payloads — proof the
  JS decompression fallback engaged and downloaded/decompressed all three payloads, not an
  assumption from reading the settings.
- The page's loading UI rendered and the progress bar advanced past 95% over repeated attempts.
- The `.jslib`'s exported symbol names, and the Emscripten helpers it calls, all survive Unity's
  dead-code stripping in the actual shipped, gzip-compressed `framework.js` — decompressed and
  grepped directly from both builds' output. The build script's own same-task check
  (`ReportJslibSurvival`) originally read the compressed bytes as if they were plain text and
  reported every symbol absent; that was fixed in this same commit via `ReadPossiblyGzippedText`,
  which gunzip-decompresses `.unityweb` files before scanning, and the independent review
  confirmed it now reports all eight symbols present (zero absent) across two separate builds.

**NOT verified — could not be, in this task's environment:**
- Whether the session actually boots to the patient-context / instructions screen. Headless
  Chromium/Edge with software WebGL (SwiftShader) did not complete a full boot within this task's
  time budget across several attempts with increasing wait times; there were no JavaScript errors
  in the console, so this reads as a headless-rendering performance limitation rather than a build
  defect, but that is an inference, not a confirmation. **This must be the first thing a human
  checks on a real tablet or desktop browser.**
- Everything under "Trial mechanics," "Session flow," "Thai typography," and "Performance" above
  — none of it can be observed from a loading screen that never finished loading.
- The texture format on real target hardware (see Part 1).
