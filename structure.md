# One Back Task — Architecture & Structure

**Project:** One Back Task Game (MCI Cognitive Therapy Platform)
**Unity:** 6000.5.7f1 · URP 2D · uGUI · Input System · Newtonsoft JSON
**Target:** WebGL, played in a **tablet browser**
**Status:** Design complete and approved 2026-08-15. Ready for implementation planning.

---

## 1. Locked Decisions

These were settled during design and are not open for re-litigation without an explicit change.

| # | Decision | Choice |
|---|---|---|
| 1 | Tier 1 (Easy) | 1-back, reference card re-shown before the probe — **reshow at 7.5 s** |
| 2 | Tier 2 (Medium) | Same task, **reshow at 5.5 s** |
| 3 | Tier 3 (Hard) | Same task, **reshow at 3.5 s** |
| 4 | Trial schedule | **20 scored trials, 6 targets (30%)**, scheduled — not random |
| 5 | Scoring | **Two separate numbers**: game score (patient) vs clinical score (platform) |
| 6 | Delivery | WebGL in a tablet browser; patient context injected at startup |
| 7 | Onboarding | Instructions → 4 unscored practice trials → 20 scored trials |
| 8 | Language | **Thai only** for all patient-facing text |
| 9 | Tier 5 lures | **In.** 2 scheduled lures per session, flagged in telemetry |
| 10 | Priming display | **In (§6.2a).** Tier 4/5 shows `stream[0..n-1]` unscored before trial 1, so no scored trial ever judges against a card the patient never saw |
| 11 | Tier 4 "2-back task" | **Legacy, not on the Home menu**, kept for future use. Former Tier 2: `SingleCard`, no lures. **Naming mismatch:** the tier is actually n = 1; the name is a label only |
| 12 | Tier 5 "3-back task" | **Legacy, not on the Home menu**, kept for future use. Former Tier 3: `SingleCard`, 2 lures. **Naming mismatch:** the tier is actually n = 2; the name is a label only |

---

## 2. The Unifying Insight

All five tiers are the **same algorithm**. Once Tier 1 chains — each round's probe becomes
the next round's reference — it *is* a 1-back in which the reference card is re-displayed.

| Tier | Label | n | Presentation strategy |
|---|---|---|---|
| 1 | Easy | 1 | `ReshowReference` — display card `i-1`, then card `i` (7.5 s exposure) |
| 2 | Medium | 1 | `ReshowReference` (5.5 s exposure) |
| 3 | Hard | 1 | `ReshowReference` (3.5 s exposure) |
| 4 | "2-back task" (legacy) | 1 | `SingleCard` — display card `i` only |
| 5 | "3-back task" (legacy) | 2 | `SingleCard` — display card `i` only, 2 lures |

Consequences:

- One sequence generator, one trial runner, **two presentation strategies**
- No branching game loops and no duplicated scoring paths
- Tiers 4 and 5 are preserved configs, not reachable from the Home menu; a real 3-back is a config row, not new code

---

## 3. Module Layout

Pure logic is separated from Unity so scoring is testable in EditMode without entering Play mode.

```
Assets/Scripts/
├── Core/            no UnityEngine dependency -> EditMode testable
│   ├── TierConfig.cs           n, trialCount, targetRate, displayMs, presentation
│   ├── SequenceGenerator.cs    builds the card stream + target schedule
│   ├── TrialPlan.cs            one trial: cards to show, probe, isTarget, isPractice
│   ├── TrialResult.cs          raw outcome of one executed trial
│   ├── ComboTracker.cs         streak -> multiplier
│   ├── GameScorer.cs           base + speed + combo      (patient-facing)
│   ├── ClinicalScorer.cs       accuracy, d-prime, RT     (platform-facing)
│   └── SignalDetection.cs      d-prime, log-linear corrected
│
├── Session/         Unity, but presentation-agnostic
│   ├── SessionContext.cs       patientId, tier, lang, sessionId  (injected)
│   ├── SessionController.cs    Instructions -> Practice -> Ready -> Scored -> Summary
│   └── TrialRunner.cs          present -> prompt -> capture response -> feedback
│
├── Presentation/    Unity + uGUI
│   ├── CardView.cs
│   ├── screen controllers
│   └── Strings.cs              Thai string table, no hardcoded UI text
│
├── Telemetry/
│   ├── ITelemetrySink.cs       stub now, real endpoint later
│   ├── UnityWebRequestSink.cs  WebGL-safe transport
│   ├── OfflineQueue.cs         PlayerPrefs-backed, flushes on next launch
│   └── SessionPayload.cs       DTOs
│
└── Platform/
    └── WebBridge.jslib         reads URL params out of the browser
```

### Boundary rules

- `Core/` must never reference `UnityEngine`. This is what makes the scoring unit-testable.
- `Session/` may use Unity but must not know which *screen* is showing.
- `Presentation/` may not compute score or decide correctness — it displays and reports taps.
- `Telemetry/` is reached only through `ITelemetrySink`, so the transport swaps freely.

---

## 4. Data Flow

```
WebBridge (URL params)
      │
      ▼
SessionContext ──► SessionController ──► selects TierConfig
                          │
                          ▼
                  SequenceGenerator
                          │  builds the FULL 24-trial plan
                          │  (4 practice + 20 scored) UP FRONT
                          ▼
                    List<TrialPlan>
                          │
                          ▼
                     TrialRunner  ──── executes each plan
                          │
                          ▼
                   List<TrialResult>
                          │
              ┌───────────┴───────────┐
              ▼                       ▼
         GameScorer             ClinicalScorer
      (points, combo)      (accuracy, d-prime, RT)
              │                       │
              └───────────┬───────────┘
                          ▼
                   ITelemetrySink
                   one batched send
```

**Why the schedule is generated up front:** it makes the 6-target count *guaranteed* rather
than probabilistic, and it makes any session reproducible from a logged random seed if a
result ever needs auditing.

---

## 5. Platform Constraints (WebGL / tablet browser)

These are hard constraints, not preferences.

| Constraint | Consequence |
|---|---|
| `System.Net.Http` does not function in WebGL | `UnityWebRequest` only, throughout |
| No threads in WebGL | No blocking waits; coroutines / awaitables only |
| Touch-first on tablet | Large hit targets, no hover-dependent affordances |
| `PlayerPrefs` maps to IndexedDB | Offline cache is **best-effort** — the browser can clear it |
| Browser frame-locked timing | RT resolution ≈ 16ms; recorded honestly, not implied as ms-precise |
| Thai text | TMP font asset with Thai glyph coverage; raised line height for stacked tone marks; Thai line-breaking; adds ~1–3MB to the download |

Patient context (`patient_id`, `tier`, `lang`) arrives as **URL query params**, with a JS
bridge as fallback. It is never baked into the build — a compiled-in `patient_id` would mean
one build per patient.

`lang` is parsed and carried but **currently ignored** — decision #8 is Thai-only. It is
reserved so adding a second language later is a string table, not a plumbing change.

Backend is treated as **not yet live**. Telemetry goes behind a swappable sink with a stub
implementation, built against the agreed payload contract.

---

## 6. Trial Engine

### 6.1 The blank gap is load-bearing

Every card-to-card transition passes through a blank frame. This is **not** visual polish.

The original spec does `sprite = previous` → wait → `sprite = current`. On a **match** trial
the screen therefore never changes, and the patient can answer YES off a visual non-event
without using memory at all. The blank makes match and non-match transitions visually
identical, so only recall can separate them.

```
Tier 1-3: [ reference 7500/5500/3500 ] -> [ BLANK 2000 ] -> [ probe 7500/5500/3500 ] -> [ prompt ]
                                       -> [ feedback 1200 ] -> [ BLANK 500 ] -> next trial

Tier 4/5: [ probe 5500 ] -> [ prompt ]
                         -> [ feedback 2000 ] -> [ BLANK 2000 ] -> next trial
```

### 6.2 Sequence generation

A stream of `n + 20` cards is drawn from the 22-card deck. Trial `i` judges `stream[i]`
against `stream[i-n]`.

Targets are placed by schedule first, then non-target cards are filled in.

**Constraints:**

- exactly **6 targets** in 20 trials
- never two adjacent targets
- never a gap longer than **5** non-targets
- the **first scored trial is never a target**
- non-targets are forced `!= stream[i-n]`, so no accidental target can sneak in
- the plan is **seeded, and the seed is logged** — any session is reproducible for audit

The only deliberate exception to "no accidental repeats" is the Tier 5 lure (§6.3), which is a
non-target that *does* repeat `stream[i-1]`. Lures are placed by schedule, never by accident.

**Practice block:** generated by the same generator — 4 trials, 1–2 targets, same constraints.

### 6.2a Priming display (Tier 4 / 5 only) — resolves R66

`SingleCard` presentation shows each stream card exactly once (§2). Trial 1 therefore asks the
patient to compare `stream[n]` against `stream[0..n-1]` — cards that were never displayed. Worse,
`stream[0]` is forced non-target (§6.2), so a patient who always answers **No** scores trial 1
correctly without using memory at all — the exact failure a criterion-only patient exploits, and
what the accuracy/criterion split exists to catch.

**Fix: prime the block.** Before the first scored trial, display `stream[0]` through `stream[n-1]`
in sequence — Tier 4: 1 card; Tier 5: 2 cards — each shown for `ProbeMs`, separated by
`InterTrialMs` (the gap already used between trials in `SingleCard` mode). Note this is
`InterTrialMs`, not `BlankMs`: §6.4's table has `BlankMs = 0` for Tier 4/5 — that field belongs to
Tier 1-3's reference→probe transition and does not apply here. Otherwise:

- no response prompt, no RT clock, no scoring
- the patient may not skip or shorten it
- these cards are not trials: no `TrialResult`, not counted toward the 20 scored trials, not present
  in the payload's trial list — but the plan still logs the seed and the priming card ids, so the
  reproducibility guarantee in §6.2 covers them too

Applies to Tier 4 and Tier 5's scored block **and** to their practice block (both are
`SingleCard`). Tiers 1-3 (`ReshowReference`) need nothing — every trial already re-displays its own
reference, so there is no unseen-reference case to prime away.

**Interruption during priming:** a blur restarts priming from `stream[0]`. Nothing has been scored
yet, so a clean restart is simpler than partial-credit bookkeeping and no less valid.

Session totals (§6.4) gain one Probe-length beat per priming card — negligible against the ~2
minute total; §6.4's table is annotated rather than restated.

### 6.3 Lures (Tier 5 only) — IN

A *lure* is a card matching `stream[i-1]` but **not** `stream[i-2]`. It feels like a repeat,
and the correct answer is NO.

- exactly **2 lures** scheduled per session
- accidental lures are **forbidden** everywhere else, so the count is exact
- each lure trial is flagged in telemetry as `is_lure: true`

Lures are what separate genuine 2-back tracking from "did I see this card recently?".
Lure-trial false-alarm rate is a distinct clinical signal and should be analysable on its own.

### 6.4 Timing

All values are config-driven, not hardcoded.

| Phase | Easy (1) | Medium (2) | Hard (3) | Tier 4 / 5 (legacy) |
|---|---|---|---|---|
| Reference | 7.5 s | 5.5 s | 3.5 s | — |
| Blank (reference → probe) | 2.0 s | 2.0 s | 2.0 s | — |
| Probe | 7.5 s | 5.5 s | 3.5 s | 5.5 s |
| Prompt → response | ≤ 5.0 s | ≤ 5.0 s | ≤ 5.0 s | ≤ 10.0 s |
| Feedback | 1.2 s | 1.2 s | 1.2 s | 2.0 s |
| Inter-trial gap | 0.5 s | 0.5 s | 0.5 s | 2.0 s |

**Session totals (worst case, 20 scored trials, every trial runs to the response timeout):**
Easy ≈ 8 min · Medium ≈ 6.6 min · Hard ≈ 5.2 min · plus onboarding ≈ 1 min. Tier 4/5 gains one
Probe+InterTrialMs beat per priming card at the top of each block (§6.2a) — Tier 4 +1 beat,
Tier 5 +2 beats.

### 6.5 Reaction time

- measured with `Stopwatch`, never `Time.time`
- clock starts on the frame the prompt **actually paints**, not when the logic fires
- resolution ≈ 16ms (browser frame-locked) and is reported honestly in telemetry

### 6.6 Outcome classification

Every trial lands in exactly one bucket.

| | Answered YES | Answered NO | No response |
|---|---|---|---|
| **Target** | Hit | Miss | Omission |
| **Non-target** | False alarm | Correct rejection | Omission |

**Two overrides**, both of which remove the trial from the valid pool:

- `RT < 150ms` = **Anticipation**. Flagged and excluded from d-prime regardless of whether the
  answer happened to be correct.
- **Invalidated** — the tab lost visibility mid-trial (§9.3). The patient never saw the card,
  so the trial is excluded from every score rather than recorded as a failure.

**Classification precedence is ordered, and the order is load-bearing:**

```
1. Invalidated   the patient never saw the card - nothing else can mean anything
2. Omission      no answer given
3. Anticipation  RT < 150ms
4. Hit / Miss / FalseAlarm / CorrectRejection
```

**Omission must be tested before Anticipation.** A trial with no answer carries `-1` as its
reaction time sentinel, and `-1 < 150` is true — so an implementation that checks the
anticipation threshold first classifies *every omission as an anticipation*. Both are excluded
from d-prime, so the totals would still look plausible while `omission_count` read zero and
`anticipation_count` absorbed them, sending a false "the patient is guessing impulsively" signal
about someone who in fact did not respond at all.

---

## 7. Scoring

Two independent numbers computed over the same `List<TrialResult>`. Practice trials are
excluded from both.

### 7.1 Game score — patient-facing

| Condition | Effect |
|---|---|
| Correct | **+50** |
| Correct and RT ≤ 1000ms | **+20** additional |
| Streak ≥ 5 | **×1.5** on that trial, continuing while the streak holds |
| Wrong or omission | 0, streak resets |
| Anticipation (RT < 150ms) | **−15**, streak resets |

The anticipation penalty applies **regardless of correctness**. This fixes the original spec,
in which a wrong 50ms guess escaped the penalty entirely because the check sat behind an
`if (!isCorrect) return 0;`.

Displayed total **floors at 0** — no patient is shown a negative score.
Theoretical maximum: **1960**.

### 7.2 Clinical score — platform-facing

Computed over scored trials only.

- **counts:** hits · misses · false alarms · correct rejections · omissions · anticipations
- **`accuracy_percent`** over *valid* trials (omissions and anticipations excluded)
- **`d_prime`** = `Z(H) − Z(FA)`, log-linear corrected:
  `H = (hits + 0.5) / (validTargets + 1)`, `FA = (falseAlarms + 0.5) / (validNonTargets + 1)`

  > Denominators are computed from **valid** trials, not fixed at 7 and 15. Omissions and
  > anticipations remove trials from the pool, so hardcoding the full-session counts would
  > inflate d-prime on any session that had them. With all 20 trials valid the denominators
  > are 7 and 15, giving a ceiling of **3.30**. It can never return infinity.
- **`criterion_c`** = `−0.5 × (Z(H) + Z(FA))` — response bias. Catches the patient who
  simply answers NO to everything.
- **`mean_rt_ms`** and **`median_rt_ms`**, correct trials only
- **`lure_false_alarm_rate`** (Tier 5 only)
- **`data_quality: "low"`** when omissions or anticipations exceed 25% of trials

### 7.3 normalized_score — PROPOSED, needs clinical sign-off

```
normalized_score = clamp(100 × (0.6 × d_prime / 3.30 + 0.4 × accuracy_proportion), 0, 100)
```

Weighted toward d-prime because it is bias-corrected; accuracy is retained so the number
stays intuitive to a clinician reading it cold.

**This formula is a clinical decision, not an engineering one, and must be approved by
whoever owns the clinical side before it is trusted.**

> **Known behaviour to weigh when approving it.** Because d-prime is computed over *valid*
> trials with the log-linear correction, a session with few valid targets produces a high hit
> rate from thin data. Worked example: a patient who answers only 3 of the 6 targets — all
> correctly — and all 14 non-targets correctly gets `validTargets = 3`, a corrected hit rate of
> 3.5/4 = 0.875, d′ ≈ 2.98, and **`normalized_score` 94**. Their 3 omissions are 15% of the
> session, under the 25% bar, so `data_quality` still reads **"ok"**.
>
> That is the specification behaving exactly as written, not a defect — omissions are excluded
> rather than counted as failures, which is the right call clinically. But it means a high
> normalized score can rest on a small number of responses. Anyone reading the score should read
> `valid_trials` and `omissions` beside it, and the sign-off should decide whether 25% is the
> right threshold or whether `normalized_score` should be suppressed below some minimum
> `valid_trials` count.

---

## 8. UI, Scene & Copy

### 8.1 One scene, screens toggled

`MainGame.unity` holds every screen as a sibling GameObject under a single Canvas, activated
by `SessionController`.

**No scene loading after boot.** WebGL additive scene loads stall on first access, and a stall
between trials would corrupt reaction time.

### 8.2 Canvas setup

Tablet browsers vary widely in size and orientation, so the layout is responsive rather than
betting on one form factor.

| Element | Setting |
|---|---|
| Canvas | Screen Space – Overlay |
| CanvasScaler | Scale With Screen Size · reference **1200×1600** · Match **0.5** |
| Card | **45% of the shorter screen axis**, `AspectRatioFitter` — never cropped, never dominant |
| YES / NO buttons | Bottom-anchored · each **≥ 25% screen width**, **≥ 120px tall** |
| Trial counter | Top-left |
| Score | Top-right |
| Feedback text | Centre overlay |
| Feedback icon (✓/✗ badge) | Top-right, beside Score — beside the Skip button during the Guided Tutorial / Practice trials |

Button targets sit far above the 44px minimum because **tremor is common in this population**.

### 8.3 card_back.png fills the blank phases

Blank phases show the card back, **not** an empty rect. It is equally information-free, but it
keeps a card-shaped object on screen so there is no layout jump between phases — and the
transition *into* a match trial looks exactly like the transition into a non-match one.

This works together with §6.1: the blank gap removes the visual cue, and the card back removes
the layout cue.

### 8.4 Screens

| Screen | Purpose |
|---|---|
| Boot | Read URL params, validate, **fail loudly** if `patient_id` is missing |
| Instructions | The rule, shown with real card sprites as a worked example |
| Practice | Trial screen + `แบบฝึกหัด` badge + coaching feedback |
| Ready | Single large start button — the patient controls when measurement begins |
| Trial | The scored loop |
| Summary | Score, accuracy, encouragement |

### 8.5 Lures must be invisible

A lure trial (§6.3) is rendered **identically to every other trial**. No badge, no tint, no
timing difference, no distinct feedback string.

The `is_lure` flag exists for telemetry only and must never reach the presentation layer.
Practice-block coaching text must not mention lures either — a patient who learns the concept
stops being a valid measurement of it.

### 8.6 Thai typography

**Font: Sarabun** — the Thai government standard UI face. Free, and built for legibility-first
screens.

- TMP font asset, **Thai + Latin + digits** subset
- **Line height raised ~25%**, or stacked tone marks clip against the ascender

**Thai line-breaking is a real trap.** Thai has no inter-word spaces and TMP ships no Thai word
segmentation, so auto-wrap breaks mid-word. Rather than fight it: keep every string short
enough to hand-break with an explicit `\n`. Robust, and it costs nothing.

### 8.7 Draft copy

> Needs a **native speaker + clinical review** before shipping. Wording for an MCI audience
> should be simple, polite and non-pressuring.

| Key | Thai |
|---|---|
| Prompt, tier 1–4 | ไพ่ใบนี้เหมือนกับใบก่อนหน้าหรือไม่? |
| Prompt, tier 5 | ไพ่ใบนี้เหมือนกับไพ่เมื่อสองใบก่อนหรือไม่? |
| Yes / No | ใช่ / ไม่ใช่ |
| Correct / Wrong | ถูกต้อง! / ไม่ถูกต้อง |
| Timeout | หมดเวลา |
| Counter | ข้อ 3 / 20 |
| Score | คะแนน |
| Ready | พร้อมเริ่มหรือยัง? → เริ่ม |
| Practice badge | แบบฝึกหัด |
| Summary | สรุปผล · ตอบถูก 17 จาก 20 ข้อ |

All strings live in `Presentation/Strings.cs`. **No hardcoded UI text anywhere.**

### 8.8 Two deliberate accessibility choices

1. **No countdown timer during the response phase.** A visible clock creates time pressure that
   inflates anticipatory responses and contaminates RT. Trial progress is shown instead.
2. **Feedback carries text + icon + colour together**, never colour alone — red/green
   discrimination degrades with age.

---

## 9. Telemetry, Error Handling & Tests

### 9.1 Clean domain shape, adapted at the edge

The original doc wraps each event in a `phase_code` / `metric_code` / `event_value` envelope —
a generic EAV shape presumably shared across games on the platform.

**`SessionPayload` stays readable; `UnityWebRequestSink` translates** into whatever envelope the
backend actually wants. This is precisely why `ITelemetrySink` exists: the backend's shape can
change without touching game code.

**Additions beyond the original payload:**

| Field | Why |
|---|---|
| `sequence_seed` | Replays any session exactly, for audit |
| `n_back`, `presentation` | Tier semantics are explicit, not inferred from a number |
| `is_target`, `is_lure`, `is_practice` | Per-trial classification |
| `outcome` | The six-way bucket (§6.6), not a bare `answer_correct` bool |
| `client.rt_resolution_ms: 16` | The data states its own precision |

```json
{
  "session_id": "uuid",
  "patient_id": "...",
  "game_code": "ONE_BACK_TASK",
  "difficulty_tier": 4,
  "n_back": 1,
  "presentation": "single_card",
  "sequence_seed": 483920175,
  "started_at": "...",
  "ended_at": "...",
  "session_status": "completed",
  "client": { "platform": "webgl", "rt_resolution_ms": 16, "app_version": "1.0.0" },

  "trials": [
    {
      "sequence_no": 1,
      "is_practice": false,
      "is_target": false,
      "is_lure": false,
      "reference_card": "9. The Hermit",
      "probe_card": "13. Death",
      "player_answer": "no",
      "outcome": "correct_rejection",
      "response_time_ms": 487,
      "display_time_ms": 3000,
      "points_awarded": 50,
      "combo_streak": 1,
      "occurred_at": "..."
    }
  ],

  "game_score": {
    "total_points": 1340,
    "max_possible": 1960,
    "best_streak": 7
  },

  "clinical": {
    "hits": 5, "misses": 1, "false_alarms": 2, "correct_rejections": 12,
    "omissions": 0, "anticipations": 0,
    "accuracy_percent": 85.0,
    "d_prime": 1.76, "criterion_c": 0.09,
    "mean_rt_ms": 892, "median_rt_ms": 850,
    "lure_false_alarm_rate": 0.5,
    "normalized_score": 66,
    "data_quality": "ok"
  }
}
```

> The example above is arithmetically consistent and doubles as a test fixture:
> 5 hits + 1 miss = 6 targets · 2 false alarms + 12 correct rejections = 14 non-targets ·
> accuracy = 17/20 = 85% · `H = 5.5/7 = .7857` → `Z = .792` · `FA = 2.5/15 = .1667` →
> `Z = −.967` · `d' = 1.76` · `c = −0.5(.792 − .967) = 0.09` ·
> `normalized = 100 × (0.6 × 1.76/3.30 + 0.4 × 0.85) = 66`.

**`reference_card` in `single_card` mode** is the *logical* comparison target — the card at
`i-n` that the patient must recall. It is not re-displayed. Only `reshow_reference` mode (tiers 1-3)
puts it back on screen.

**Fields that are omitted rather than guessed.** Four keys are absent from the JSON when their
value is not genuinely known. An absent key is a readable "we do not know"; a fabricated one is
a falsehood that survives into a patient record looking like data.

| Key | Omitted when | Why omission beats a placeholder |
|---|---|---|
| `tier_defaulted` | `false` | Presence *is* the signal — it only appears when the tier had to be defaulted. |
| `lure_false_alarm_rate` | the tier schedules no lures | Tiers 1–4 have no lures; `0.0` would read as "no lure errors", the opposite of "not measured". |
| `occurred_at` | `TrialRunner` did not stamp the trial | Falling back to `started_at` yields 24 identical, well-formed, plausible timestamps — trial pacing is then unreconstructable and nothing looks wrong. |
| `display_time_ms` | `outcome == "invalidated"` | An invalidated trial means the tab was backgrounded and **the patient never saw the card**. Emitting the nominal `3000` alongside it affirmatively claims three seconds of screen time for the one trial class defined by its absence. |

> **Task 12 obligation.** `TrialRunner` must set `TrialResult.OccurredAt` as each response window
> closes. Until it does, `occurred_at` is legitimately absent from every trial — which is the
> intended behaviour, not a gap to paper over in the payload builder.

### 9.2 Send policy — the patient is never blocked on the network

- **One batched POST** at session end
- 10s timeout · **3 retries** at 1s / 2s / 4s backoff
- On final failure → `OfflineQueue` (PlayerPrefs, FIFO, capped ~20 sessions)
- Queue is **flushed on next boot**, before the new session starts
- **The Summary screen shows regardless of send status**

### 9.3 Error handling

Four cases that actually matter in a browser.

| Case | Behaviour |
|---|---|
| **Missing `patient_id` at boot** | Hard fail, clinician-facing message. A session without identity is unusable data — better to refuse than collect an orphan. |
| **Tab backgrounded mid-trial** | **Invalidate the in-flight trial**, exclude from scoring, pause, resume from the next trial. A naive implementation would record a 4s "miss" the patient never had a chance at. |
| **Patient closes the tab** | `session_status: "abandoned"`, flushed via `navigator.sendBeacon` in the jslib bridge. Partial data beats none, clearly labelled as partial. |
| **Missing card sprite** | Fail **at boot** with the offending names listed. Never mid-session. |

Invalid tier defaults to Tier 1 and sets `tier_defaulted: true` in the payload.

### 9.4 Test plan

The `Core/` boundary (§3) earns its keep here — all EditMode tests run in under a second with
no Play mode.

**EditMode — `SequenceGenerator`, across 1000 seeds:**

- exactly 6 targets, every time
- no two adjacent targets
- no gap longer than 5
- first scored trial is never a target
- non-targets never equal `stream[i-n]`
- Tier 5: exactly 2 lures, zero accidental ones
- identical output for an identical seed

**EditMode — `SignalDetection`:**

- known d-prime reference values
- log-linear correction prevents infinity at 6/6 hits with 0 false alarms
- ceiling is 3.30 for the 6/14 design

**EditMode — `GameScorer`:**

- each rule in isolation
- the combo boundary at **exactly** 5
- anticipation penalty fires on wrong answers too
- displayed total floors at 0

**EditMode — `ClinicalScorer`:**

- accuracy excludes omissions and anticipations
- `data_quality` flips at >25%

**PlayMode:**

- full session runs through to Summary
- timeout path produces an Omission
- focus-loss invalidates the in-flight trial
- **the blank gap really renders between reference and probe** — this is the bit holding the
  whole test's validity up (§6.1)

**Manual, on device — unavoidable:**

- real tablet browser, both orientations
- Thai glyphs render unclipped
- offline run queues, then flushes on next launch

---

## 10. Corrections to the Original Prompt Doc

`ONE_BACK_TASK_CLAUDE_CODE_PROMPT.md` contains errors that this architecture fixes.

### Blocking

- **Random card selection breaks the test.** `Random.Range` over the deck gives a ~1-in-22
  match rate — an expected 0.5 matches across 10 trials. Most sessions would contain zero
  YES trials, a patient could answer NO every time and score 100%, and d-prime would be
  uncomputable. **Fixed by:** scheduled targets (decision #4).
- **Asset name mismatch.** `D:\Claude\Card game\Tarot Cats\` holds **22** cards
  (`0. The Fool` … `21. The World`) plus `card_back.png`. The doc hardcodes 21 names starting
  at `1. The Fool`, omits `The Hermit` entirely, and disagrees on `Justice` (8 vs 9),
  `The Star` (16 vs 17) and `The Tower` (17 vs 16). **Fixed by:** loading the folder rather
  than hardcoding a name list.

### Bugs

- `DisplayCardSequence()` shows `previousCard` on round 1, which is `null` — the first round
  renders an empty card.
- `LogEvent("timeout", null, false)` does not compile; `false` cannot bind to `int points`.
- Display time contradicts itself: overview 3s, code `2.0f`, config `2.0`, handoff 3s.
- "Retry logic" is claimed but absent — `SaveToLocalStorage` writes to PlayerPrefs and
  nothing ever reads it back.
- `Time.time` for reaction time is frame-quantized and pauses with timescale.
  **Fixed by:** `Stopwatch` / `realtimeSinceStartupAsDouble`.
- `System.Net.Http.HttpClient` cannot work on the chosen WebGL target.
- `patient_id` baked into `Resources/config.json` implies one build per patient.

---

## 11. Open Items

Design is complete. These are external approvals, not open engineering questions — none of them
block starting the build.

| # | Item | Owner | Blocks |
|---|---|---|---|
| 1 | `normalized_score` formula (§7.3) is a clinical decision, not an engineering one | Clinical lead | Trusting the number, not shipping the code |
| 2 | Thai copy (§8.7) needs native speaker + clinical review for an MCI audience | Native speaker + clinical | Patient-facing release |
| 3 | Backend endpoint + auth are not live; built against a stub sink | Platform team | Real telemetry, not the game |
| 4 | Confirm the platform's event envelope so `UnityWebRequestSink` maps correctly (§9.1) | Platform team | Sink adapter only |
| 5 | Response timeout for Easy/Medium/Hard is 5 s (was 10 s), which changes omission rates — not comparable with data collected earlier | Clinical lead | Cross-session comparison, not the code |
| 6 | Medium and Hard no longer differ by memory load, only by exposure time (all three are n = 1 reshow) | Clinical lead | Interpreting difficulty as a memory-load ladder |
| 7 | Practice runs before the Home screen, so it uses the URL `tier`, not the difficulty the patient chooses | Engineering | Practice matching the chosen difficulty |
| 8 | Payload `difficulty_tier` 2/3 changed meaning: was `single_card` (1-back / 2-back), now `reshow_reference`; the old configs are tiers 4/5 | Platform team | Backend interpreting historical tier values |
