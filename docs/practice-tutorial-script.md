# Practice-State Visual Novel Tutorial — Script Draft

Persona-4-style dialogue overlay for the game's existing **Practice** phase
(`SessionController.Phase.Practice`, Tier 1, 4 trials, unscored). Portrait
anchored right, name-plate + dialogue box across the bottom, advance
indicator bottom-right — per the reference screenshot.

Mascot name used below: **Dobby**.

**No code has been touched for this revision — script/doc only, per
instruction. Everything below is still a design draft to confirm before any
implementation work starts.**

## Ground truth this script is built on (confirmed against the codebase)

- Practice is **exactly 4 trials**, Tier 1 rules (1-back, reference card
  reshown), **no lures**, and is never scored (`SessionContext` sends it in
  telemetry but `ClinicalScorer` throws if a practice trial reaches it).
- Real per-trial phase order and timing: **reference** (card face-up,
  5500 ms) → **blank** (card back, 2000 ms) → **probe** (card face-up,
  5500 ms) → **prompt** (probe flips back to its *back* again, Yes/No panel
  goes live, ≤10000 ms) → **feedback** (2000 ms) → practice-only coaching
  line (2000 ms) → inter-trial gap (2000 ms).
- **The probe card is hidden before the question is asked.** The player is
  comparing two remembered cards, not looking at anything when they answer.
- Real prompt sentence: *"ไพ่ใบนี้เหมือนกับใบก่อนหน้าหรือไม่?"* ("Is this
  card the same as the previous one?"), answered with buttons **ใช่** (Yes) /
  **ไม่ใช่** (No).
- **Deterministic practice answer key (the 4 real Practice trials):**
  Trial 1 = No, Trial 2 = Yes, Trial 3 = No, Trial 4 = Yes.
- Feedback isn't binary. Five outcomes reach the feedback beat: **Hit** /
  **CorrectRejection** (both "correct"), **Miss** / **FalseAlarm** (both
  "incorrect but not scolded" — the game's own copy says "look again," never
  scolds), **Omission** (timed out), **Anticipation** (answered in
  <150 ms — treated as "too fast," not "wrong"), **Invalidated** (tab lost
  focus mid-trial — doesn't count).
- The game's real coaching copy **never names the card** — a documented,
  test-pinned clinical constraint (spec 8.5: don't reveal target/lure
  structure). This script follows the same rule and only ever says "this
  card" / "the previous card."
- All shipped game copy is **Thai-only**; there's no English strings table
  yet. This script is written in English as a design draft — treat it as
  the thing to translate/localize, not drop-in game text.
- Cards are the 22 Tarot Major Arcana. The script never names a specific
  one, by design (see above).

## Structure (updated this revision)

Teaching now happens **once**, up front, as a single interactive walkthrough
("Guided Tutorial") — not repeated across all 4 practice trials. It is
gated by player taps rather than fixed timers, and **loops on a wrong
answer**: if the player answers incorrectly, Dobby re-teaches with a fresh
demo pair and asks again, until the player gets it right. Only then does
the real, normally-timed 4-trial Practice phase begin.

The Guided Tutorial uses its **own demo card pair**, separate from the real
Practice deck/answer key — so retries and mistakes here never touch the
telemetry or the deterministic Trial-1–4 answer key described above. This
keeps the measured 4-trial practice block clinically clean (see project
memory: measurement validity over fidelity — nothing here should let a
patient "pass" the real practice block without actually using recognition
memory).

---

## Guided Tutorial (single walkthrough, tap-gated, retries on wrong answer)

| ID | Speaker | Portrait | Dialogue | Trigger / branch |
| --- | --- | --- | --- | --- |
| T-01 | Dobby | `Greeting_cat` | "Hiya! I'm Dobby." | Advance on tap |
| T-02 | Dobby | `Talk1_cat` | "I'm a cat master, who will teach\nyou to play the one-back task game." | Advance on tap |
| T-02a | Dobby | `Question_cat` | "Have you played this game before?" | Advance on tap, THEN box fades out, THEN Yes/No panel goes live (same tap-then-real-buttons pattern as T-07) → branches below |
| T-02a-Yes | — | — | — | Answer = Yes → skip the rest of this walkthrough, the 4 Practice trials, and Closing entirely; go straight to the 20 scored trials (`GuidedTutorialRunner.SkippedToScored`) |
| T-03 | Dobby | `Talk2_cat` | "Well then, let's try one real example first." | Answer = No → advance on tap. This line IS the reply to "no" - it only shows on that branch. |
| T-04 | Dobby | `Spell_cat` | "Careful — the first card flips face\ndown before I ask. Answer from memory." | Card 1 starts to flip open (face-up) and holds. **Does not** advance to the next card until the player taps to advance. |
| T-05 | Dobby | `Ball_cat` | "...and away it goes." | Auto, no tap needed: card 1 flips to its back; hold **2000 ms**; then auto-continue to T-06. |
| T-06 | Dobby | `Spell_cat` | "The second card is coming.\nYou need to realize: is it the same?" | Card 2 starts to flip open (face-up) and holds. **Does not** advance until the player taps to advance. |
| T-07 | Dobby | `Question_cat` | "Tap Yes (ใช่) if they matched, No\n(ไม่ใช่) if not. Nothing's scored yet." | Card 2 flips back to its back (hidden); Yes/No panel goes live; waits for the player's answer.[^timeout] → branches below |

**Branch from T-07:**

| ID | Speaker | Portrait | Dialogue | Trigger / branch |
| --- | --- | --- | --- | --- |
| T-08-Right | Dobby | `Happy_cat` | "That's it — you've got it!" | Answer correct → proceed to T-09 |
| T-08-Wrong | Dobby | `Sad_cat` | "Not quite — let's try that again\nwith a fresh pair." | Answer incorrect → **loop back to T-04** with a new demo reference/probe pair.[^retry-pair] Repeats until the player answers correctly — no cap on attempts. |
| T-09 | Dobby | `Ball_cat` | "Ready? Four cards — let's go!" | Advance on tap → starts the real Practice phase, Trial 1 (`Phase.Practice`) |

[^timeout]: **Decided: no timeout.** Unlike the real trials' ≤10000 ms
    window, the tutorial's demo question waits indefinitely for an answer —
    it isn't scored, so there's no reason to rush a first-time player.

[^retry-pair]: **Decided: a retry draws a fresh pair — both cards.** T-08-Wrong
    loops back to T-04 with a brand-new reference *and* probe card, not the
    same two repeated, so each attempt still exercises real recognition
    memory rather than a memorized pair.

---

## Real practice trials (Trials 1–4, `Phase.Practice`, normal auto-paced timing)

No further step-by-step teaching here — the walkthrough above already
covered the mechanics once. These 4 trials run at the game's real fixed
timing and use the real deterministic answer key (**Trial 1 → No, Trial 2
→ Yes, Trial 3 → No, Trial 4 → Yes**), each ending in the Feedback Bank
below.

| ID | Speaker | Portrait | Dialogue | Trigger / branch |
| --- | --- | --- | --- | --- |
| Q{n}-A | Dobby | `Talk1_cat` | "Card 1 — take a good look." | Auto-advance after 5500 ms (reference phase; card face-up) |
| Q{n}-B | Dobby | `Talk2_cat` | "...and away it goes." | Auto-advance after 2000 ms (blank phase; card flips to back) |
| Q{n}-C | Dobby | `Talk1_cat` | "Here's the next card.\nCompare it to the one you just saw." | Auto-advance after 5500 ms (probe phase; card face-up) |
| Q{n}-D | Dobby | `Question_cat` | "Same as before? Yes or No —\nyou've got ten seconds." | Probe card flips back to *its back*; Yes/No panel goes live; waits for player input, ≤10000 ms → branches to **Feedback Bank** below |

Instantiate as **Q1-A..D, Q2-A..D, Q3-A..D, Q4-A..D**. After Q4's feedback
beat, go to **Closing** instead of looping back to `Q{n+1}-A`.

## Feedback Bank (shared — reused after every Q{n}-D)

| ID | Speaker | Portrait | Dialogue | Trigger / branch |
| --- | --- | --- | --- | --- |
| FB-HIT | Dobby | `Happy_cat` | "That's it — well spotted!" | Outcome = Hit or CorrectRejection → proceed to next trial (or Closing after Trial 4) |
| FB-MISS | Dobby | `Sad_cat` | "Not quite that time.\nNo worries — look closer next round." | Outcome = Miss or FalseAlarm → proceed |
| FB-SLOW | Dobby | `Talk2_cat` | "Time ran out on that one!\nTry to answer a little quicker." | Outcome = Omission (timeout) → proceed |
| FB-FAST | Dobby | `Talk1_cat` | "Whoa, speedy paws!\nTake a breath and really look first." | Outcome = Anticipation (<150 ms tap) → proceed |
| FB-SKIP | Dobby | `Ball_cat` | "That one got interrupted —\nit doesn't count. Let's move on." | Outcome = Invalidated (tab lost focus) → proceed |

Note: unlike the Guided Tutorial, these 4 real trials do **not** loop or
retry on a wrong answer — they're the actual (unscored, but real-deck,
real-answer-key) practice block, so a miss here just gets gentle feedback
and moves on, same as the shipped game's current behavior.

## Closing

| ID | Speaker | Portrait | Dialogue | Trigger / branch |
| --- | --- | --- | --- | --- |
| C-01 | Dobby | `Happy_cat` | "Nice work — practice done!" | Advance on tap |
| C-02 | Dobby | `Talk1_cat` | "You've got the hang of it now." | Advance on tap |
| C-03 | Dobby | `Talk2_cat` | "Next up: twenty real cards —\nand this time, your score counts." | Advance on tap |
| C-04 | Dobby | `Question_cat` | "Ready?" | Advance on tap → dialogue box closes, hand off to the existing Ready screen ("พร้อมเริ่มหรือยัง?" / "เริ่ม") |

---

## Portrait legend actually used

| Image | Used for |
| --- | --- |
| `Greeting_cat` | Opening greeting |
| `Talk1_cat` / `Talk2_cat` | "too fast" / "too slow" feedback in the real trials |
| `Question_cat` | Asking the player something (the Yes/No prompt, both tutorial and real trials) |
| `Spell_cat` | Revealing a card (reference and probe beats, tutorial and real trials) |
| `Think_cat` | *(still unused — no idle line needed while the player thinks; Dobby's question stays on screen)* |
| `Happy_cat` | Correct answer (tutorial retry-success, and Hit/CorrectRejection in real trials) |
| `Sad_cat` | Wrong answer (tutorial retry-fail, and Miss/FalseAlarm in real trials) — gentle, not scolding |
| `Ball_cat` | Playful filler/transition beats, plus the "invalidated/skip" outcome |

## Open items for implementation (not covered by this script)

1. No mascot art, dialogue box, or VN sequencer exists in the project yet —
   `ScreenRefs` has no field for any of this. This is a new UI layer, not a
   copy swap.
2. The Guided Tutorial's tap-gated pacing (hold on card 1, hold on card 2,
   wait for answer with no forced auto-advance) is a **different timing
   model** than the real trials' fixed timers — needs its own state machine
   in `TrialRunner`/`SessionController`, separate from the scored/practice
   trial loop, since it uses a standalone demo pair and can repeat.
3. Where Dobby's box sits relative to the existing `FeedbackText` /
   `PracticeBadge` / counter needs a layout decision.
4. Full Thai localization of every line above is still needed before this
   ships next to Thai-only UI text.
