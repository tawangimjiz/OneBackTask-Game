# One Back Task — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a Unity WebGL working-memory test — three difficulty tiers of an n-back card task — that runs in a tablet browser, scores the patient and the clinician separately, and batches telemetry to the MCI Cognitive Therapy Platform.

**Architecture:** All scoring and sequence logic lives in a `Core/` assembly compiled with `noEngineReferences: true`, so it is pure C# and testable in EditMode without entering Play mode. Unity code sits in a separate runtime assembly that consumes `Core` and never re-implements its rules. Telemetry is reached only through `ITelemetrySink`, so the transport swaps without touching the game.

**Tech Stack:** Unity 6000.5.7f1 · URP 2D · uGUI + TextMeshPro (ships inside `com.unity.ugui`) · Newtonsoft.Json (`com.unity.nuget.newtonsoft-json`) · Unity Test Framework 1.7.0 (NUnit) · WebGL build target

**Spec:** `structure.md` (project root) — read it alongside this plan. Every task below cites the spec sections it implements.

---

## Global Constraints

Every task's requirements implicitly include this section.

- **Unity version:** 6000.5.7f1. Do not upgrade or downgrade.
- **Build target:** WebGL only. Never use `System.Net.Http` — it does not function in WebGL. Use `UnityWebRequest`.
- **No threads.** WebGL is single-threaded: coroutines only, no `Task.Run`, no blocking waits, no `lock`.
- **`Assets/Scripts/Core/` must never reference `UnityEngine`.** Its asmdef sets `"noEngineReferences": true`. This is the constraint that makes the scoring unit-testable — a violation breaks the whole test strategy.
- **Reaction time uses `System.Diagnostics.Stopwatch`.** Never `Time.time`, never `Time.deltaTime` accumulation.
- **Trial counts:** 20 scored trials, 6 targets, 4 practice trials, 2 practice targets. Tier 3 additionally has exactly 2 lures.
- **Timing (ms):** reference 1500 · reference→probe blank 300 · probe 3000 · response timeout 5000 · feedback 1200 · inter-trial 500.
- **Anticipation threshold:** `RT < 150ms`.
- **Combo:** streak ≥ 5 → ×1.5, applied on the trial that reaches 5 and every trial after while the streak holds.
- **d-prime ceiling constant:** computed as `DPrime(6, 6, 0, 14)` = 3.29914. Always computed from the *design* counts, never from a session's actual valid counts.
- **All patient-facing text is Thai** and lives in `Presentation/Strings.cs`. No hardcoded UI strings anywhere else.
- **Every commit ends with the trailer** `Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>`, passed as a second `-m` argument.
- **Running tests:** use the Unity MCP tool `tests-run` with `testMode: "EditMode"` (or `"PlayMode"`), filtered by `testAssembly` / `testClass` as noted per task. All open scenes must be saved first or the run aborts.

---

## File Structure

| Path | Responsibility |
|---|---|
| `Assets/Scripts/Core/OneBack.Core.asmdef` | Pure-logic assembly, no engine references |
| `Assets/Scripts/Core/TierConfig.cs` | Per-tier constants: n, presentation, counts, timings |
| `Assets/Scripts/Core/CoreTypes.cs` | `Answer`, `TrialOutcome`, `PresentationMode`, `TrialPlan`, `TrialSchedule` |
| `Assets/Scripts/Core/SequenceGenerator.cs` | Builds the card stream + target/lure schedule from a seed |
| `Assets/Scripts/Core/SignalDetection.cs` | Inverse normal CDF, d-prime, criterion |
| `Assets/Scripts/Core/TrialResult.cs` | One executed trial + `Classify()` |
| `Assets/Scripts/Core/ComboTracker.cs` | Streak → multiplier |
| `Assets/Scripts/Core/GameScorer.cs` | Sequential patient-facing points |
| `Assets/Scripts/Core/ClinicalScorer.cs` | Accuracy, d-prime, RT, normalized score |
| `Assets/Scripts/Core/QueryStringParser.cs` | URL query → key/value map (pure) |
| `Assets/Scripts/Core/SessionPayload.cs` | Telemetry DTOs + snake_case JSON attributes |
| `Assets/Scripts/Session/SessionContext.cs` | patientId, tier, lang, sessionId |
| `Assets/Scripts/Session/SessionController.cs` | Screen state machine |
| `Assets/Scripts/Session/TrialRunner.cs` | One trial: present → prompt → capture → feedback |
| `Assets/Scripts/Session/VisibilityWatcher.cs` | Tab-focus loss → invalidate in-flight trial |
| `Assets/Scripts/Presentation/CardCatalog.cs` | Sprite loading + boot validation |
| `Assets/Scripts/Presentation/CardView.cs` | Shows a card sprite or the card back |
| `Assets/Scripts/Presentation/Strings.cs` | Thai string table |
| `Assets/Scripts/Presentation/ScreenRefs.cs` | Inspector-wired references to scene objects |
| `Assets/Scripts/Telemetry/ITelemetrySink.cs` | Transport seam |
| `Assets/Scripts/Telemetry/StubSink.cs` | Logs payload, always succeeds |
| `Assets/Scripts/Telemetry/UnityWebRequestSink.cs` | Real transport + retry |
| `Assets/Scripts/Telemetry/OfflineQueue.cs` | PlayerPrefs FIFO, flush on boot |
| `Assets/Scripts/Platform/WebBridge.cs` | jslib interop wrapper |
| `Assets/Plugins/WebGL/OneBackBridge.jslib` | Query string read + `sendBeacon` |
| `Assets/Editor/BuildMainGameScene.cs` | Programmatic scene construction |
| `Assets/Tests/EditMode/*` | Core test suite |
| `Assets/Tests/PlayMode/*` | Session integration tests |

---

## Task 1: Repository, assemblies and a green empty test run

**Spec:** §3 (module layout, boundary rules)

**Files:**
- Create: `.gitignore`
- Create: `Assets/Scripts/Core/OneBack.Core.asmdef`
- Create: `Assets/Scripts/Runtime/OneBack.Runtime.asmdef`
- Create: `Assets/Tests/EditMode/OneBack.Core.Tests.asmdef`
- Create: `Assets/Tests/EditMode/SmokeTest.cs`

**Interfaces:**
- Consumes: nothing
- Produces: assembly names `OneBack.Core`, `OneBack.Runtime`, `OneBack.Core.Tests` — every later task's asmdef references depend on these exact names.

- [ ] **Step 1: Initialise the repository**

This project is not currently a git repo. Create it before any code lands.

```bash
cd "D:/Claude/Card game/OneBackTask-Game"
git init
```

- [ ] **Step 2: Write the Unity .gitignore**

Create `.gitignore`:

```gitignore
[Ll]ibrary/
[Tt]emp/
[Oo]bj/
[Bb]uild/
[Bb]uilds/
[Ll]ogs/
[Uu]ser[Ss]ettings/
*.csproj
*.unityproj
*.sln
*.user
*.booproj
*.pidb
*.suo
.vs/
.idea/
*.apk
*.aab
*.unitypackage
sysinfo.txt
crashlytics-build.properties
```

- [ ] **Step 3: Create the Core assembly definition**

Create `Assets/Scripts/Core/OneBack.Core.asmdef`. `noEngineReferences: true` is the load-bearing setting — it makes a stray `using UnityEngine;` a compile error rather than a silent coupling.

```json
{
    "name": "OneBack.Core",
    "rootNamespace": "OneBack.Core",
    "references": [],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "Newtonsoft.Json.dll"
    ],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": true
}
```

- [ ] **Step 4: Create the Runtime assembly definition**

Create `Assets/Scripts/Runtime/OneBack.Runtime.asmdef`. This is a marker file at `Assets/Scripts/Runtime/` — but the Unity code lives in sibling folders, so instead place it at `Assets/Scripts/` level. Create it at `Assets/Scripts/OneBack.Runtime.asmdef` so it covers `Session/`, `Presentation/`, `Telemetry/` and `Platform/`, while `Core/` is claimed by its own nested asmdef.

```json
{
    "name": "OneBack.Runtime",
    "rootNamespace": "OneBack",
    "references": [
        "OneBack.Core",
        "Unity.TextMeshPro"
    ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "Newtonsoft.Json.dll"
    ],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

Delete the `Assets/Scripts/Runtime/` folder if you created it in error — the asmdef belongs at `Assets/Scripts/OneBack.Runtime.asmdef`.

- [ ] **Step 5: Create the EditMode test assembly definition**

Create `Assets/Tests/EditMode/OneBack.Core.Tests.asmdef`:

```json
{
    "name": "OneBack.Core.Tests",
    "rootNamespace": "OneBack.Core.Tests",
    "references": [
        "OneBack.Core",
        "UnityEngine.TestRunner",
        "UnityEditor.TestRunner"
    ],
    "includePlatforms": [
        "Editor"
    ],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "nunit.framework.dll",
        "Newtonsoft.Json.dll"
    ],
    "autoReferenced": false,
    "defineConstraints": [
        "UNITY_INCLUDE_TESTS"
    ],
    "versionDefines": [],
    "noEngineReferences": false
}
```

- [ ] **Step 6: Write the smoke test**

Create `Assets/Tests/EditMode/SmokeTest.cs`. This proves the test assembly compiles and can see `OneBack.Core` before any real code exists.

```csharp
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SmokeTest
    {
        [Test]
        public void TestAssemblyCompilesAndRuns()
        {
            Assert.AreEqual(4, 2 + 2);
        }
    }
}
```

- [ ] **Step 7: Run the test suite**

Use the MCP tool `assets-refresh` first to force compilation, then `tests-run`:

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
```

Expected: 1 test, PASS. If compilation fails with "Newtonsoft.Json.dll not found", remove the `precompiledReferences` entry from `OneBack.Core.asmdef` and set `"overrideReferences": false` — the package is auto-referenced and will resolve anyway.

- [ ] **Step 8: Commit**

```bash
git add .gitignore Assets/Scripts Assets/Tests Assets/Editor Assets/Scenes Assets/Settings Packages ProjectSettings
git commit -m "chore: init repo, assembly definitions and EditMode test harness" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 2: Core types and tier configuration

**Spec:** §2 (tier table), §6.4 (timing), §6.6 (outcome classification)

**Files:**
- Create: `Assets/Scripts/Core/CoreTypes.cs`
- Create: `Assets/Scripts/Core/TierConfig.cs`
- Test: `Assets/Tests/EditMode/TierConfigTests.cs`

**Interfaces:**
- Consumes: nothing
- Produces:
  - `enum PresentationMode { SingleCard, ReshowReference }`
  - `enum Answer { Yes, No, None }`
  - `enum TrialOutcome { Hit, Miss, FalseAlarm, CorrectRejection, Omission, Anticipation, Invalidated }`
  - `sealed class TrialPlan` with `int SequenceNo, bool IsPractice, bool IsTarget, bool IsLure, int ReferenceCardIndex, int ProbeCardIndex`
  - `sealed class TierConfig` with `static TierConfig ForTier(int tier)` and properties `Tier, NBack, Presentation, ScoredTrials, TargetCount, PracticeTrials, PracticeTargetCount, LureCount, MaxTargetGap, ReferenceMs, BlankMs, ProbeMs, ResponseTimeoutMs, FeedbackMs, InterTrialMs, AnticipationMs, FastAnswerMs, DeckSize`

- [ ] **Step 1: Write the failing test**

Create `Assets/Tests/EditMode/TierConfigTests.cs`:

```csharp
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class TierConfigTests
    {
        [Test]
        public void Tier1_IsOneBack_WithReshownReference()
        {
            var cfg = TierConfig.ForTier(1);
            Assert.AreEqual(1, cfg.NBack);
            Assert.AreEqual(PresentationMode.ReshowReference, cfg.Presentation);
            Assert.AreEqual(0, cfg.LureCount);
            Assert.AreEqual(1500, cfg.ReferenceMs);
            Assert.AreEqual(300, cfg.BlankMs);
        }

        [Test]
        public void Tier2_IsOneBack_SingleCard_NoReferenceDisplay()
        {
            var cfg = TierConfig.ForTier(2);
            Assert.AreEqual(1, cfg.NBack);
            Assert.AreEqual(PresentationMode.SingleCard, cfg.Presentation);
            Assert.AreEqual(0, cfg.LureCount);
            Assert.AreEqual(0, cfg.ReferenceMs);
        }

        [Test]
        public void Tier3_IsTwoBack_WithTwoLures()
        {
            var cfg = TierConfig.ForTier(3);
            Assert.AreEqual(2, cfg.NBack);
            Assert.AreEqual(PresentationMode.SingleCard, cfg.Presentation);
            Assert.AreEqual(2, cfg.LureCount);
        }

        [Test]
        public void AllTiers_ShareTrialCountsAndTimings()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                Assert.AreEqual(20, cfg.ScoredTrials, $"tier {tier} scored trials");
                Assert.AreEqual(6, cfg.TargetCount, $"tier {tier} targets");
                Assert.AreEqual(4, cfg.PracticeTrials, $"tier {tier} practice trials");
                Assert.AreEqual(2, cfg.PracticeTargetCount, $"tier {tier} practice targets");
                Assert.AreEqual(3000, cfg.ProbeMs, $"tier {tier} probe");
                Assert.AreEqual(5000, cfg.ResponseTimeoutMs, $"tier {tier} timeout");
                Assert.AreEqual(150, cfg.AnticipationMs, $"tier {tier} anticipation");
                Assert.AreEqual(1000, cfg.FastAnswerMs, $"tier {tier} fast bonus");
                Assert.AreEqual(22, cfg.DeckSize, $"tier {tier} deck");
            }
        }

        [Test]
        public void UnknownTier_FallsBackToTierOne()
        {
            Assert.AreEqual(1, TierConfig.ForTier(0).Tier);
            Assert.AreEqual(1, TierConfig.ForTier(99).Tier);
            Assert.AreEqual(1, TierConfig.ForTier(-3).Tier);
        }
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.TierConfigTests"
```

Expected: compile error — `TierConfig` does not exist.

- [ ] **Step 3: Write the core type definitions**

Create `Assets/Scripts/Core/CoreTypes.cs`:

```csharp
namespace OneBack.Core
{
    /// <summary>How a trial puts its cards on screen. See spec section 2.</summary>
    public enum PresentationMode
    {
        /// <summary>Show only the probe. The reference must be recalled. Tiers 2 and 3.</summary>
        SingleCard,

        /// <summary>Re-show the reference, then a blank, then the probe. Tier 1.</summary>
        ReshowReference
    }

    /// <summary>What the patient tapped, or that they did not tap.</summary>
    public enum Answer
    {
        Yes,
        No,
        None
    }

    /// <summary>
    /// The bucket a trial lands in. See spec section 6.6.
    /// Anticipation and Invalidated are overrides: they replace the
    /// signal-detection bucket entirely and remove the trial from the valid pool.
    /// </summary>
    public enum TrialOutcome
    {
        Hit,
        Miss,
        FalseAlarm,
        CorrectRejection,
        Omission,
        Anticipation,
        Invalidated
    }

    /// <summary>One planned trial. Produced by SequenceGenerator before any card is shown.</summary>
    public sealed class TrialPlan
    {
        /// <summary>1-based position within its own block (practice or scored).</summary>
        public int SequenceNo { get; }

        public bool IsPractice { get; }

        /// <summary>True when probe and reference are the same card.</summary>
        public bool IsTarget { get; }

        /// <summary>
        /// Tier 3 only: probe repeats the immediately preceding stream card but is NOT the
        /// n-back reference. Correct answer is No. Telemetry only — never shown to the patient.
        /// </summary>
        public bool IsLure { get; }

        /// <summary>The card at stream[i-n]. Displayed only in ReshowReference mode.</summary>
        public int ReferenceCardIndex { get; }

        /// <summary>The card at stream[i]. Always displayed.</summary>
        public int ProbeCardIndex { get; }

        public TrialPlan(int sequenceNo, bool isPractice, bool isTarget, bool isLure,
                         int referenceCardIndex, int probeCardIndex)
        {
            SequenceNo = sequenceNo;
            IsPractice = isPractice;
            IsTarget = isTarget;
            IsLure = isLure;
            ReferenceCardIndex = referenceCardIndex;
            ProbeCardIndex = probeCardIndex;
        }

        /// <summary>The answer that would be correct for this trial.</summary>
        public Answer CorrectAnswer => IsTarget ? Answer.Yes : Answer.No;
    }
}
```

- [ ] **Step 4: Write the tier configuration**

Create `Assets/Scripts/Core/TierConfig.cs`:

```csharp
using System;

namespace OneBack.Core
{
    /// <summary>
    /// Per-tier constants. All three tiers are the same algorithm with different
    /// n and presentation — see spec section 2.
    /// </summary>
    public sealed class TierConfig
    {
        public int Tier { get; private set; }
        public int NBack { get; private set; }
        public PresentationMode Presentation { get; private set; }
        public int LureCount { get; private set; }

        /// <summary>Milliseconds the reference card is shown. Zero in SingleCard mode.</summary>
        public int ReferenceMs { get; private set; }

        /// <summary>Milliseconds of card-back between reference and probe. Zero in SingleCard mode.</summary>
        public int BlankMs { get; private set; }

        // Shared across every tier.
        public int ScoredTrials => 20;
        public int TargetCount => 6;
        public int PracticeTrials => 4;

        /// <summary>
        /// Resolves the spec's "1-2 targets" range to 2. Practice is unscored, so the
        /// higher rate teaches the YES response without biasing the scored block's data.
        /// With 4 trials, no adjacent targets and trial 0 never a target, {1,3} is the
        /// only valid arrangement — practice target positions are deterministic.
        /// </summary>
        public int PracticeTargetCount => 2;

        /// <summary>Longest permitted run of consecutive non-targets.</summary>
        public int MaxTargetGap => 5;

        public int ProbeMs => 3000;
        public int ResponseTimeoutMs => 5000;
        public int FeedbackMs => 1200;
        public int InterTrialMs => 500;

        /// <summary>Below this reaction time the response is a guess, not a decision.</summary>
        public int AnticipationMs => 150;

        /// <summary>At or below this reaction time a correct answer earns the speed bonus.</summary>
        public int FastAnswerMs => 1000;

        /// <summary>Major arcana: 22 cards, indices 0-21.</summary>
        public int DeckSize => 22;

        public int NonTargetCount => ScoredTrials - TargetCount;

        private TierConfig() { }

        /// <summary>
        /// Returns the config for a tier. Unknown tiers fall back to tier 1 rather than
        /// throwing — a bad URL parameter must not stop a patient from playing.
        /// Callers should record tier_defaulted when the returned Tier differs from the request.
        /// </summary>
        public static TierConfig ForTier(int tier)
        {
            switch (tier)
            {
                case 2:
                    return new TierConfig
                    {
                        Tier = 2,
                        NBack = 1,
                        Presentation = PresentationMode.SingleCard,
                        LureCount = 0,
                        ReferenceMs = 0,
                        BlankMs = 0
                    };
                case 3:
                    return new TierConfig
                    {
                        Tier = 3,
                        NBack = 2,
                        Presentation = PresentationMode.SingleCard,
                        LureCount = 2,
                        ReferenceMs = 0,
                        BlankMs = 0
                    };
                default:
                    return new TierConfig
                    {
                        Tier = 1,
                        NBack = 1,
                        Presentation = PresentationMode.ReshowReference,
                        LureCount = 0,
                        ReferenceMs = 1500,
                        BlankMs = 300
                    };
            }
        }

        /// <summary>True when the requested tier was not recognised and tier 1 was substituted.</summary>
        public static bool IsKnownTier(int tier) => tier >= 1 && tier <= 3;
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.TierConfigTests"
```

Expected: 5 tests, all PASS.

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Core Assets/Tests/EditMode
git commit -m "feat(core): add tier configuration and core trial types" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 3: Sequence generator

**Spec:** §6.2 (generation constraints), §6.3 (lures), §4 (seed logged for audit)

This is the task that makes the test valid. Everything else measures; this decides what gets measured.

**Files:**
- Create: `Assets/Scripts/Core/SequenceGenerator.cs`
- Test: `Assets/Tests/EditMode/SequenceGeneratorTests.cs`

**Interfaces:**
- Consumes: `TierConfig`, `TrialPlan`, `PresentationMode` from Task 2
- Produces:
  - `sealed class TrialSchedule` with `IReadOnlyList<int> Stream`, `IReadOnlyList<TrialPlan> Trials`, `int Seed`, `int NBack`
  - `static class SequenceGenerator` with `TrialSchedule Generate(TierConfig cfg, int seed, bool practice)`

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/EditMode/SequenceGeneratorTests.cs`. These are property tests across 1000 seeds — a single hand-picked seed would not prove the constraints hold.

```csharp
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SequenceGeneratorTests
    {
        private const int SeedCount = 1000;

        private static IEnumerable<int> Seeds() => Enumerable.Range(1, SeedCount);

        [Test]
        public void ScoredBlock_HasExactlySixTargets_ForEveryTierAndSeed()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var s = SequenceGenerator.Generate(cfg, seed, practice: false);
                    Assert.AreEqual(6, s.Trials.Count(t => t.IsTarget),
                        $"tier {tier} seed {seed}");
                }
            }
        }

        [Test]
        public void ScoredBlock_HasTwentyTrials()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var s = SequenceGenerator.Generate(TierConfig.ForTier(tier), 42, false);
                Assert.AreEqual(20, s.Trials.Count);
            }
        }

        [Test]
        public void NoTwoAdjacentTargets()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var t = SequenceGenerator.Generate(cfg, seed, false).Trials;
                    for (int i = 1; i < t.Count; i++)
                        Assert.IsFalse(t[i].IsTarget && t[i - 1].IsTarget,
                            $"adjacent targets at {i}, tier {tier} seed {seed}");
                }
            }
        }

        [Test]
        public void FirstScoredTrialIsNeverATarget()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                    Assert.IsFalse(SequenceGenerator.Generate(cfg, seed, false).Trials[0].IsTarget,
                        $"tier {tier} seed {seed}");
            }
        }

        [Test]
        public void NoNonTargetRunLongerThanFive()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var t = SequenceGenerator.Generate(cfg, seed, false).Trials;
                    int run = 0;
                    foreach (var trial in t)
                    {
                        run = trial.IsTarget ? 0 : run + 1;
                        Assert.LessOrEqual(run, cfg.MaxTargetGap,
                            $"run {run} tier {tier} seed {seed}");
                    }
                }
            }
        }

        [Test]
        public void TargetFlagAlwaysMatchesCardEquality()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                foreach (var trial in SequenceGenerator.Generate(cfg, seed, false).Trials)
                    Assert.AreEqual(trial.ProbeCardIndex == trial.ReferenceCardIndex, trial.IsTarget,
                        $"tier {tier} seed {seed} trial {trial.SequenceNo}");
            }
        }

        [Test]
        public void Tier3_HasExactlyTwoLures_AndNoAccidentalOnes()
        {
            var cfg = TierConfig.ForTier(3);
            foreach (var seed in Seeds())
            {
                var s = SequenceGenerator.Generate(cfg, seed, false);
                Assert.AreEqual(2, s.Trials.Count(t => t.IsLure), $"seed {seed}");

                // A lure is probe == previous stream card. Count them directly from the
                // stream and require the flags to agree exactly - no accidental repeats.
                for (int i = 0; i < s.Trials.Count; i++)
                {
                    int streamIndex = cfg.NBack + i;
                    bool repeatsPrevious = s.Stream[streamIndex] == s.Stream[streamIndex - 1];
                    bool isTarget = s.Trials[i].IsTarget;
                    Assert.AreEqual(repeatsPrevious && !isTarget, s.Trials[i].IsLure,
                        $"seed {seed} trial {i + 1}");
                }
            }
        }

        [Test]
        public void Tiers1And2_HaveNoLuresAtAll()
        {
            foreach (var tier in new[] { 1, 2 })
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                    Assert.AreEqual(0,
                        SequenceGenerator.Generate(cfg, seed, false).Trials.Count(t => t.IsLure),
                        $"tier {tier} seed {seed}");
            }
        }

        [Test]
        public void SameSeedProducesIdenticalSchedule()
        {
            var cfg = TierConfig.ForTier(3);
            var a = SequenceGenerator.Generate(cfg, 12345, false);
            var b = SequenceGenerator.Generate(cfg, 12345, false);

            CollectionAssert.AreEqual(a.Stream, b.Stream);
            for (int i = 0; i < a.Trials.Count; i++)
            {
                Assert.AreEqual(a.Trials[i].ProbeCardIndex, b.Trials[i].ProbeCardIndex);
                Assert.AreEqual(a.Trials[i].ReferenceCardIndex, b.Trials[i].ReferenceCardIndex);
                Assert.AreEqual(a.Trials[i].IsTarget, b.Trials[i].IsTarget);
                Assert.AreEqual(a.Trials[i].IsLure, b.Trials[i].IsLure);
            }
        }

        [Test]
        public void DifferentSeedsProduceDifferentSchedules()
        {
            var cfg = TierConfig.ForTier(2);
            var a = SequenceGenerator.Generate(cfg, 1, false);
            var b = SequenceGenerator.Generate(cfg, 2, false);
            CollectionAssert.AreNotEqual(a.Stream, b.Stream);
        }

        [Test]
        public void EveryCardIndexIsWithinTheDeck()
        {
            var cfg = TierConfig.ForTier(3);
            foreach (var seed in Seeds())
            foreach (var card in SequenceGenerator.Generate(cfg, seed, false).Stream)
            {
                Assert.GreaterOrEqual(card, 0, $"seed {seed}");
                Assert.Less(card, cfg.DeckSize, $"seed {seed}");
            }
        }

        [Test]
        public void PracticeBlock_HasFourTrialsAndTwoTargetsAtPositionsTwoAndFour()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                var cfg = TierConfig.ForTier(tier);
                foreach (var seed in Seeds())
                {
                    var t = SequenceGenerator.Generate(cfg, seed, practice: true).Trials;
                    Assert.AreEqual(4, t.Count, $"tier {tier} seed {seed}");
                    Assert.AreEqual(2, t.Count(x => x.IsTarget), $"tier {tier} seed {seed}");
                    Assert.IsTrue(t.All(x => x.IsPractice), $"tier {tier} seed {seed}");
                    // {1,3} zero-based is the only arrangement satisfying the constraints.
                    Assert.IsFalse(t[0].IsTarget);
                    Assert.IsTrue(t[1].IsTarget);
                    Assert.IsFalse(t[2].IsTarget);
                    Assert.IsTrue(t[3].IsTarget);
                }
            }
        }

        [Test]
        public void PracticeBlock_NeverContainsLures()
        {
            var cfg = TierConfig.ForTier(3);
            foreach (var seed in Seeds())
                Assert.AreEqual(0,
                    SequenceGenerator.Generate(cfg, seed, true).Trials.Count(t => t.IsLure),
                    $"seed {seed}");
        }

        [Test]
        public void SequenceNumbersAreOneBasedAndContiguous()
        {
            var s = SequenceGenerator.Generate(TierConfig.ForTier(2), 7, false);
            for (int i = 0; i < s.Trials.Count; i++)
                Assert.AreEqual(i + 1, s.Trials[i].SequenceNo);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.SequenceGeneratorTests"
```

Expected: compile error — `SequenceGenerator` and `TrialSchedule` do not exist.

- [ ] **Step 3: Write the generator**

Create `Assets/Scripts/Core/SequenceGenerator.cs`.

The approach is **generate then validate, re-rolling on failure**. Constructing a schedule that satisfies every constraint by direct construction is fiddly and easy to get subtly wrong; rejection sampling with an explicit validator makes the constraints readable and lets the same validator run inside the tests. Acceptance rate is roughly 1 in 10, so the attempt loop terminates in microseconds.

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBack.Core
{
    /// <summary>A fully planned block of trials plus the card stream that produced it.</summary>
    public sealed class TrialSchedule
    {
        public IReadOnlyList<int> Stream { get; }
        public IReadOnlyList<TrialPlan> Trials { get; }
        public int Seed { get; }
        public int NBack { get; }

        public TrialSchedule(IReadOnlyList<int> stream, IReadOnlyList<TrialPlan> trials,
                             int seed, int nBack)
        {
            Stream = stream;
            Trials = trials;
            Seed = seed;
            NBack = nBack;
        }
    }

    /// <summary>
    /// Builds the card stream and target schedule up front, before the first card is shown.
    /// Generating ahead of time is what makes the target count guaranteed rather than
    /// probabilistic, and what makes a session reproducible from its logged seed.
    /// See spec sections 4, 6.2 and 6.3.
    /// </summary>
    public static class SequenceGenerator
    {
        private const int MaxAttempts = 10000;

        public static TrialSchedule Generate(TierConfig cfg, int seed, bool practice)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));

            int trials = practice ? cfg.PracticeTrials : cfg.ScoredTrials;
            int targets = practice ? cfg.PracticeTargetCount : cfg.TargetCount;
            int lures = practice ? 0 : cfg.LureCount;
            int n = cfg.NBack;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                // Derive a distinct RNG per attempt so a rejected layout is never retried.
                var rng = new Random(unchecked(seed * 397 + attempt));

                bool[] isTarget = BuildTargetSchedule(rng, trials, targets, cfg.MaxTargetGap);
                if (isTarget == null) continue;

                bool[] isLure = BuildLureSchedule(rng, trials, lures, isTarget);
                if (isLure == null) continue;

                int[] stream = BuildStream(rng, cfg, trials, n, isTarget, isLure);
                if (stream == null) continue;

                var plans = new List<TrialPlan>(trials);
                for (int t = 0; t < trials; t++)
                {
                    plans.Add(new TrialPlan(
                        sequenceNo: t + 1,
                        isPractice: practice,
                        isTarget: isTarget[t],
                        isLure: isLure[t],
                        referenceCardIndex: stream[t],
                        probeCardIndex: stream[n + t]));
                }

                var schedule = new TrialSchedule(stream, plans, seed, n);
                if (Validate(schedule, cfg, trials, targets, lures)) return schedule;
            }

            throw new InvalidOperationException(
                $"Could not build a valid schedule for tier {cfg.Tier} seed {seed} " +
                $"in {MaxAttempts} attempts. Constraints are over-tightened.");
        }

        /// <summary>
        /// Places targets: exactly <paramref name="targets"/>, never adjacent, index 0 never a
        /// target, and no run of non-targets longer than <paramref name="maxGap"/>.
        /// Returns null when this draw does not satisfy the constraints.
        /// </summary>
        private static bool[] BuildTargetSchedule(Random rng, int trials, int targets, int maxGap)
        {
            var slots = new bool[trials];

            // Candidate positions exclude index 0.
            var candidates = Enumerable.Range(1, trials - 1).ToList();
            Shuffle(rng, candidates);

            int placed = 0;
            foreach (var pos in candidates)
            {
                if (placed == targets) break;
                bool leftBusy = pos > 0 && slots[pos - 1];
                bool rightBusy = pos < trials - 1 && slots[pos + 1];
                if (leftBusy || rightBusy) continue;
                slots[pos] = true;
                placed++;
            }

            if (placed != targets) return null;

            int run = 0;
            foreach (var isT in slots)
            {
                run = isT ? 0 : run + 1;
                if (run > maxGap) return null;
            }

            return slots;
        }

        /// <summary>
        /// Places lures among non-target trials. A lure needs its own probe to repeat the
        /// previous stream card, so it must not sit adjacent to a target or to another lure -
        /// otherwise the repeat it needs is already spoken for.
        /// Returns null when placement fails.
        /// </summary>
        private static bool[] BuildLureSchedule(Random rng, int trials, int lures, bool[] isTarget)
        {
            var slots = new bool[trials];
            if (lures == 0) return slots;

            var candidates = new List<int>();
            for (int t = 1; t < trials; t++)
            {
                if (isTarget[t]) continue;
                if (isTarget[t - 1]) continue;                    // previous probe is pinned
                if (t + 1 < trials && isTarget[t + 1]) continue;  // next probe would be pinned to it
                candidates.Add(t);
            }

            Shuffle(rng, candidates);

            int placed = 0;
            foreach (var pos in candidates)
            {
                if (placed == lures) break;
                if ((pos > 0 && slots[pos - 1]) || (pos < trials - 1 && slots[pos + 1])) continue;
                slots[pos] = true;
                placed++;
            }

            return placed == lures ? slots : null;
        }

        /// <summary>
        /// Fills the card stream. Length is n + trials: the first n cards prime the
        /// comparison and are never themselves judged.
        /// Returns null when a constraint cannot be met with this draw.
        /// </summary>
        private static int[] BuildStream(Random rng, TierConfig cfg, int trials, int n,
                                         bool[] isTarget, bool[] isLure)
        {
            int deck = cfg.DeckSize;
            var stream = new int[n + trials];

            // Priming cards: distinct from each other so no accidental repeat exists at the start.
            stream[0] = rng.Next(deck);
            for (int i = 1; i < n; i++)
                stream[i] = PickDifferent(rng, deck, stream[i - 1]);

            for (int t = 0; t < trials; t++)
            {
                int i = n + t;
                int reference = stream[t];
                int previous = stream[i - 1];

                if (isTarget[t])
                {
                    stream[i] = reference;
                }
                else if (isLure[t])
                {
                    // Lure repeats the previous stream card but must not equal the reference.
                    if (previous == reference) return null;
                    stream[i] = previous;
                }
                else
                {
                    // Plain non-target: differ from the reference, and never repeat the
                    // previous card - that would be an unscheduled lure.
                    int pick = PickExcluding(rng, deck, reference, previous);
                    if (pick < 0) return null;
                    stream[i] = pick;
                }
            }

            return stream;
        }

        private static int PickDifferent(Random rng, int deck, int exclude)
        {
            int pick = rng.Next(deck - 1);
            return pick >= exclude ? pick + 1 : pick;
        }

        /// <summary>Picks a card that is neither of the two excluded values. -1 if impossible.</summary>
        private static int PickExcluding(Random rng, int deck, int excludeA, int excludeB)
        {
            var allowed = new List<int>(deck);
            for (int c = 0; c < deck; c++)
                if (c != excludeA && c != excludeB) allowed.Add(c);

            if (allowed.Count == 0) return -1;
            return allowed[rng.Next(allowed.Count)];
        }

        private static void Shuffle<T>(Random rng, IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>
        /// Final gate. Every constraint from spec 6.2 and 6.3 is re-checked here against the
        /// finished schedule, so a bug in placement cannot leak into a session.
        /// </summary>
        private static bool Validate(TrialSchedule s, TierConfig cfg, int trials,
                                     int expectedTargets, int expectedLures)
        {
            var t = s.Trials;
            if (t.Count != trials) return false;
            if (t.Count(x => x.IsTarget) != expectedTargets) return false;
            if (t.Count(x => x.IsLure) != expectedLures) return false;
            if (t[0].IsTarget) return false;

            for (int i = 1; i < t.Count; i++)
                if (t[i].IsTarget && t[i - 1].IsTarget) return false;

            int run = 0;
            foreach (var trial in t)
            {
                run = trial.IsTarget ? 0 : run + 1;
                if (run > cfg.MaxTargetGap) return false;
            }

            for (int i = 0; i < t.Count; i++)
            {
                if ((t[i].ProbeCardIndex == t[i].ReferenceCardIndex) != t[i].IsTarget) return false;

                int streamIndex = s.NBack + i;
                bool repeatsPrevious = s.Stream[streamIndex] == s.Stream[streamIndex - 1];
                bool shouldBeLure = repeatsPrevious && !t[i].IsTarget;
                if (shouldBeLure != t[i].IsLure) return false;
            }

            foreach (var card in s.Stream)
                if (card < 0 || card >= cfg.DeckSize) return false;

            return true;
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.SequenceGeneratorTests"
```

Expected: 14 tests, all PASS. The 1000-seed loops take a few seconds — that is normal and still far faster than any Play mode test.

If `Tier3_HasExactlyTwoLures_AndNoAccidentalOnes` fails on rare seeds, the lure candidate filter is too permissive; do not loosen the test — tighten `BuildLureSchedule`.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Core/SequenceGenerator.cs Assets/Tests/EditMode/SequenceGeneratorTests.cs
git commit -m "feat(core): add seeded sequence generator with scheduled targets and lures" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 4: Signal detection — inverse normal CDF, d-prime, criterion

**Spec:** §7.2 (d-prime with log-linear correction, criterion), §7.3 (ceiling constant)

**Files:**
- Create: `Assets/Scripts/Core/SignalDetection.cs`
- Test: `Assets/Tests/EditMode/SignalDetectionTests.cs`

**Interfaces:**
- Consumes: nothing
- Produces: `static class SignalDetection` with
  - `double InverseNormalCdf(double p)`
  - `double DPrime(int hits, int validTargets, int falseAlarms, int validNonTargets)`
  - `double Criterion(int hits, int validTargets, int falseAlarms, int validNonTargets)`
  - `double DesignCeiling(int targetCount, int nonTargetCount)`

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/EditMode/SignalDetectionTests.cs`:

```csharp
using System;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SignalDetectionTests
    {
        private const double Tol = 1e-4;

        [Test]
        public void InverseNormalCdf_AtHalf_IsZero()
        {
            Assert.AreEqual(0.0, SignalDetection.InverseNormalCdf(0.5), 1e-9);
        }

        [Test]
        public void InverseNormalCdf_MatchesKnownQuantiles()
        {
            Assert.AreEqual(1.6448536, SignalDetection.InverseNormalCdf(0.95), Tol);
            Assert.AreEqual(1.9599640, SignalDetection.InverseNormalCdf(0.975), Tol);
            Assert.AreEqual(2.3263479, SignalDetection.InverseNormalCdf(0.99), Tol);
            Assert.AreEqual(-1.6448536, SignalDetection.InverseNormalCdf(0.05), Tol);
            Assert.AreEqual(-2.3263479, SignalDetection.InverseNormalCdf(0.01), Tol);
        }

        [Test]
        public void InverseNormalCdf_IsAntisymmetric()
        {
            foreach (var p in new[] { 0.001, 0.02, 0.1, 0.3, 0.45 })
                Assert.AreEqual(-SignalDetection.InverseNormalCdf(p),
                                 SignalDetection.InverseNormalCdf(1 - p), Tol, $"p={p}");
        }

        [Test]
        public void InverseNormalCdf_RejectsOutOfRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(0.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(1.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(-0.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => SignalDetection.InverseNormalCdf(1.5));
        }

        [Test]
        public void DPrime_ForTheSpecWorkedExample_Is1Point76()
        {
            // Spec section 9.1: 5 hits of 6 targets, 2 false alarms of 14 non-targets.
            Assert.AreEqual(1.76, SignalDetection.DPrime(5, 6, 2, 14), 0.005);
        }

        [Test]
        public void Criterion_ForTheSpecWorkedExample_Is0Point09()
        {
            Assert.AreEqual(0.09, SignalDetection.Criterion(5, 6, 2, 14), 0.005);
        }

        [Test]
        public void DPrime_PerfectPerformance_IsFiniteAndHitsTheCeiling()
        {
            double perfect = SignalDetection.DPrime(6, 6, 0, 14);
            Assert.IsFalse(double.IsInfinity(perfect), "log-linear correction must prevent infinity");
            Assert.IsFalse(double.IsNaN(perfect));
            Assert.AreEqual(3.29914, perfect, 0.001);
        }

        [Test]
        public void DPrime_ChanceResponding_IsNearZero()
        {
            // Same proportion of yes-responses to targets and non-targets = no sensitivity.
            Assert.AreEqual(0.0, SignalDetection.DPrime(3, 6, 7, 14), 0.05);
        }

        [Test]
        public void DPrime_AlwaysSayingNo_IsNegativeOrZeroAndFinite()
        {
            double d = SignalDetection.DPrime(0, 6, 0, 14);
            Assert.IsFalse(double.IsInfinity(d));
            Assert.Less(d, 0.5);
        }

        [Test]
        public void Criterion_DetectsYesBias()
        {
            // Many hits AND many false alarms = liberal bias = negative criterion.
            Assert.Less(SignalDetection.Criterion(6, 6, 10, 14), 0.0);
        }

        [Test]
        public void Criterion_DetectsNoBias()
        {
            // Few of both = conservative bias = positive criterion.
            Assert.Greater(SignalDetection.Criterion(1, 6, 0, 14), 0.0);
        }

        [Test]
        public void DesignCeiling_UsesDesignCountsNotSessionCounts()
        {
            Assert.AreEqual(3.29914, SignalDetection.DesignCeiling(6, 14), 0.001);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.SignalDetectionTests"
```

Expected: compile error — `SignalDetection` does not exist.

- [ ] **Step 3: Write the implementation**

Create `Assets/Scripts/Core/SignalDetection.cs`. The inverse normal CDF uses Peter Acklam's rational approximation, accurate to about 1.15e-9 across the whole domain — far beyond what a 20-trial design needs, and it has no dependencies.

```csharp
using System;

namespace OneBack.Core
{
    /// <summary>
    /// Signal detection theory measures. See spec section 7.2.
    ///
    /// Every rate uses the log-linear correction (add 0.5 to each count, 1 to each total),
    /// which keeps d-prime finite when a patient scores perfectly or not at all. Without it,
    /// a hit rate of 1.0 sends Z to infinity and the session produces no usable number.
    /// </summary>
    public static class SignalDetection
    {
        private static readonly double[] A =
        {
            -3.969683028665376e+01,  2.209460984245205e+02, -2.759285104469687e+02,
             1.383577518672690e+02, -3.066479806614716e+01,  2.506628277459239e+00
        };

        private static readonly double[] B =
        {
            -5.447609879822406e+01,  1.615858368580409e+02, -1.556989798598866e+02,
             6.680131188771972e+01, -1.328068155288572e+01
        };

        private static readonly double[] C =
        {
            -7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00,
            -2.549732539343734e+00,  4.374664141464968e+00,  2.938163982698783e+00
        };

        private static readonly double[] D =
        {
             7.784695709041462e-03,  3.224671290700398e-01,  2.445134137142996e+00,
             3.754408661907416e+00
        };

        private const double PLow = 0.02425;
        private const double PHigh = 1.0 - PLow;

        /// <summary>
        /// Quantile function of the standard normal distribution (probit).
        /// Acklam's rational approximation, |error| &lt; 1.15e-9.
        /// </summary>
        public static double InverseNormalCdf(double p)
        {
            if (p <= 0.0 || p >= 1.0 || double.IsNaN(p))
                throw new ArgumentOutOfRangeException(nameof(p), p, "p must be strictly between 0 and 1");

            double q, r;

            if (p < PLow)
            {
                q = Math.Sqrt(-2.0 * Math.Log(p));
                return (((((C[0] * q + C[1]) * q + C[2]) * q + C[3]) * q + C[4]) * q + C[5]) /
                        ((((D[0] * q + D[1]) * q + D[2]) * q + D[3]) * q + 1.0);
            }

            if (p <= PHigh)
            {
                q = p - 0.5;
                r = q * q;
                return (((((A[0] * r + A[1]) * r + A[2]) * r + A[3]) * r + A[4]) * r + A[5]) * q /
                       (((((B[0] * r + B[1]) * r + B[2]) * r + B[3]) * r + B[4]) * r + 1.0);
            }

            q = Math.Sqrt(-2.0 * Math.Log(1.0 - p));
            return -(((((C[0] * q + C[1]) * q + C[2]) * q + C[3]) * q + C[4]) * q + C[5]) /
                     ((((D[0] * q + D[1]) * q + D[2]) * q + D[3]) * q + 1.0);
        }

        private static double HitRate(int hits, int validTargets) =>
            (hits + 0.5) / (validTargets + 1.0);

        private static double FalseAlarmRate(int falseAlarms, int validNonTargets) =>
            (falseAlarms + 0.5) / (validNonTargets + 1.0);

        /// <summary>
        /// Sensitivity: Z(hit rate) - Z(false alarm rate).
        ///
        /// Denominators come from VALID trial counts, not the design counts. Omissions,
        /// anticipations and invalidated trials remove trials from the pool; using the full
        /// session counts here would inflate d-prime on any session that had them.
        /// </summary>
        public static double DPrime(int hits, int validTargets, int falseAlarms, int validNonTargets)
        {
            if (validTargets < 0 || validNonTargets < 0)
                throw new ArgumentOutOfRangeException(nameof(validTargets), "counts must be non-negative");

            return InverseNormalCdf(HitRate(hits, validTargets))
                 - InverseNormalCdf(FalseAlarmRate(falseAlarms, validNonTargets));
        }

        /// <summary>
        /// Response bias: -0.5 * (Z(H) + Z(FA)).
        /// Positive means conservative (biased toward No), negative means liberal (biased
        /// toward Yes). This is what catches the patient who simply answers No to everything.
        /// </summary>
        public static double Criterion(int hits, int validTargets, int falseAlarms, int validNonTargets)
        {
            return -0.5 * (InverseNormalCdf(HitRate(hits, validTargets))
                         + InverseNormalCdf(FalseAlarmRate(falseAlarms, validNonTargets)));
        }

        /// <summary>
        /// The maximum d-prime this study design can produce: every target hit, no false alarms.
        ///
        /// Always call this with the DESIGN counts (6 and 14), never a session's actual valid
        /// counts. A session with omissions has fewer valid trials and therefore a lower
        /// natural ceiling - normalising against that would hand an easier scale to the
        /// patient who responded least.
        /// </summary>
        public static double DesignCeiling(int targetCount, int nonTargetCount) =>
            DPrime(targetCount, targetCount, 0, nonTargetCount);
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.SignalDetectionTests"
```

Expected: 12 tests, all PASS.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Core/SignalDetection.cs Assets/Tests/EditMode/SignalDetectionTests.cs
git commit -m "feat(core): add signal detection measures with log-linear correction" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 5: Trial result, outcome classification and combo tracking

**Spec:** §6.6 (classification and the two overrides), §7.1 (combo)

**Files:**
- Create: `Assets/Scripts/Core/TrialResult.cs`
- Create: `Assets/Scripts/Core/ComboTracker.cs`
- Test: `Assets/Tests/EditMode/TrialResultTests.cs`
- Test: `Assets/Tests/EditMode/ComboTrackerTests.cs`

**Interfaces:**
- Consumes: `TrialPlan`, `Answer`, `TrialOutcome`, `TierConfig` from Task 2
- Produces:
  - `sealed class TrialResult` with `TrialPlan Plan`, `Answer Answer`, `int ResponseTimeMs`, `bool Invalidated`, `TrialOutcome Outcome`, `int PointsAwarded` (settable), `int ComboStreakAfter` (settable), and `static TrialOutcome Classify(TrialPlan plan, Answer answer, int rtMs, bool invalidated, int anticipationMs)`
  - `sealed class ComboTracker` with `int CurrentStreak`, `int BestStreak`, `void RegisterCorrect()`, `void RegisterIncorrect()`, `bool IsComboActive`, `double Multiplier`

- [ ] **Step 1: Write the failing classification tests**

Create `Assets/Tests/EditMode/TrialResultTests.cs`:

```csharp
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class TrialResultTests
    {
        private const int Anticipation = 150;

        private static TrialPlan Target() =>
            new TrialPlan(1, false, isTarget: true, isLure: false, referenceCardIndex: 5, probeCardIndex: 5);

        private static TrialPlan NonTarget() =>
            new TrialPlan(1, false, isTarget: false, isLure: false, referenceCardIndex: 5, probeCardIndex: 9);

        [Test]
        public void TargetAnsweredYes_IsHit()
        {
            Assert.AreEqual(TrialOutcome.Hit,
                TrialResult.Classify(Target(), Answer.Yes, 800, false, Anticipation));
        }

        [Test]
        public void TargetAnsweredNo_IsMiss()
        {
            Assert.AreEqual(TrialOutcome.Miss,
                TrialResult.Classify(Target(), Answer.No, 800, false, Anticipation));
        }

        [Test]
        public void NonTargetAnsweredYes_IsFalseAlarm()
        {
            Assert.AreEqual(TrialOutcome.FalseAlarm,
                TrialResult.Classify(NonTarget(), Answer.Yes, 800, false, Anticipation));
        }

        [Test]
        public void NonTargetAnsweredNo_IsCorrectRejection()
        {
            Assert.AreEqual(TrialOutcome.CorrectRejection,
                TrialResult.Classify(NonTarget(), Answer.No, 800, false, Anticipation));
        }

        [Test]
        public void NoAnswer_IsOmission_ForBothTrialTypes()
        {
            Assert.AreEqual(TrialOutcome.Omission,
                TrialResult.Classify(Target(), Answer.None, -1, false, Anticipation));
            Assert.AreEqual(TrialOutcome.Omission,
                TrialResult.Classify(NonTarget(), Answer.None, -1, false, Anticipation));
        }

        [Test]
        public void FastAnswer_IsAnticipation_EvenWhenItWouldHaveBeenCorrect()
        {
            Assert.AreEqual(TrialOutcome.Anticipation,
                TrialResult.Classify(Target(), Answer.Yes, 100, false, Anticipation));
            Assert.AreEqual(TrialOutcome.Anticipation,
                TrialResult.Classify(NonTarget(), Answer.No, 42, false, Anticipation));
        }

        [Test]
        public void AnticipationBoundary_IsExclusive()
        {
            // 149ms is anticipation, 150ms is a real response.
            Assert.AreEqual(TrialOutcome.Anticipation,
                TrialResult.Classify(Target(), Answer.Yes, 149, false, Anticipation));
            Assert.AreEqual(TrialOutcome.Hit,
                TrialResult.Classify(Target(), Answer.Yes, 150, false, Anticipation));
        }

        [Test]
        public void Invalidated_OutranksEveryOtherClassification()
        {
            Assert.AreEqual(TrialOutcome.Invalidated,
                TrialResult.Classify(Target(), Answer.Yes, 800, true, Anticipation));
            Assert.AreEqual(TrialOutcome.Invalidated,
                TrialResult.Classify(Target(), Answer.None, -1, true, Anticipation));
            Assert.AreEqual(TrialOutcome.Invalidated,
                TrialResult.Classify(NonTarget(), Answer.Yes, 10, true, Anticipation));
        }

        [Test]
        public void ConstructorClassifiesOnCreation()
        {
            var r = new TrialResult(NonTarget(), Answer.No, 487, false, Anticipation);
            Assert.AreEqual(TrialOutcome.CorrectRejection, r.Outcome);
            Assert.AreEqual(487, r.ResponseTimeMs);
        }

        [Test]
        public void CorrectHelper_IsTrueOnlyForHitsAndCorrectRejections()
        {
            Assert.IsTrue(new TrialResult(Target(), Answer.Yes, 800, false, Anticipation).IsCorrect);
            Assert.IsTrue(new TrialResult(NonTarget(), Answer.No, 800, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.No, 800, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(NonTarget(), Answer.Yes, 800, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.None, -1, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 50, false, Anticipation).IsCorrect);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 800, true, Anticipation).IsCorrect);
        }

        [Test]
        public void CountsTowardValidPool_ExcludesOmissionAnticipationAndInvalidated()
        {
            Assert.IsTrue(new TrialResult(Target(), Answer.Yes, 800, false, Anticipation).CountsTowardValidPool);
            Assert.IsTrue(new TrialResult(Target(), Answer.No, 800, false, Anticipation).CountsTowardValidPool);
            Assert.IsFalse(new TrialResult(Target(), Answer.None, -1, false, Anticipation).CountsTowardValidPool);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 50, false, Anticipation).CountsTowardValidPool);
            Assert.IsFalse(new TrialResult(Target(), Answer.Yes, 800, true, Anticipation).CountsTowardValidPool);
        }
    }
}
```

- [ ] **Step 2: Write the failing combo tests**

Create `Assets/Tests/EditMode/ComboTrackerTests.cs`:

```csharp
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class ComboTrackerTests
    {
        [Test]
        public void StartsAtZeroWithNoCombo()
        {
            var c = new ComboTracker();
            Assert.AreEqual(0, c.CurrentStreak);
            Assert.AreEqual(0, c.BestStreak);
            Assert.IsFalse(c.IsComboActive);
            Assert.AreEqual(1.0, c.Multiplier, 1e-9);
        }

        [Test]
        public void ComboActivatesAtExactlyFive()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 4; i++) c.RegisterCorrect();
            Assert.IsFalse(c.IsComboActive, "four in a row must not trigger the combo");
            Assert.AreEqual(1.0, c.Multiplier, 1e-9);

            c.RegisterCorrect();
            Assert.AreEqual(5, c.CurrentStreak);
            Assert.IsTrue(c.IsComboActive, "the fifth correct answer triggers the combo");
            Assert.AreEqual(1.5, c.Multiplier, 1e-9);
        }

        [Test]
        public void ComboPersistsBeyondFive()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 9; i++) c.RegisterCorrect();
            Assert.AreEqual(9, c.CurrentStreak);
            Assert.IsTrue(c.IsComboActive);
            Assert.AreEqual(1.5, c.Multiplier, 1e-9);
        }

        [Test]
        public void IncorrectResetsStreakAndCombo()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 6; i++) c.RegisterCorrect();
            c.RegisterIncorrect();
            Assert.AreEqual(0, c.CurrentStreak);
            Assert.IsFalse(c.IsComboActive);
            Assert.AreEqual(1.0, c.Multiplier, 1e-9);
        }

        [Test]
        public void BestStreakSurvivesAReset()
        {
            var c = new ComboTracker();
            for (int i = 0; i < 7; i++) c.RegisterCorrect();
            c.RegisterIncorrect();
            c.RegisterCorrect();
            Assert.AreEqual(1, c.CurrentStreak);
            Assert.AreEqual(7, c.BestStreak);
        }
    }
}
```

- [ ] **Step 3: Run both test classes to verify they fail**

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
```

Expected: compile errors — `TrialResult` and `ComboTracker` do not exist. The Task 2-4 tests will not run until this compiles; that is expected.

- [ ] **Step 4: Write the trial result**

Create `Assets/Scripts/Core/TrialResult.cs`:

```csharp
namespace OneBack.Core
{
    /// <summary>One executed trial. Classification happens once, at construction.</summary>
    public sealed class TrialResult
    {
        public TrialPlan Plan { get; }
        public Answer Answer { get; }

        /// <summary>Milliseconds from prompt paint to tap. -1 when no answer was given.</summary>
        public int ResponseTimeMs { get; }

        /// <summary>The tab lost visibility mid-trial: the patient never saw the card.</summary>
        public bool Invalidated { get; }

        public TrialOutcome Outcome { get; }

        /// <summary>Assigned by GameScorer as the session runs.</summary>
        public int PointsAwarded { get; set; }

        /// <summary>Streak value immediately after this trial was scored.</summary>
        public int ComboStreakAfter { get; set; }

        public TrialResult(TrialPlan plan, Answer answer, int responseTimeMs,
                           bool invalidated, int anticipationMs)
        {
            Plan = plan;
            Answer = answer;
            ResponseTimeMs = responseTimeMs;
            Invalidated = invalidated;
            Outcome = Classify(plan, answer, responseTimeMs, invalidated, anticipationMs);
        }

        /// <summary>
        /// Places a trial in exactly one bucket. See spec section 6.6.
        ///
        /// Order matters. Invalidated outranks everything - the patient never saw the card,
        /// so nothing about their response means anything. Anticipation outranks the
        /// signal-detection buckets, because a sub-150ms tap is a guess whether or not it
        /// happened to land on the right answer.
        /// </summary>
        public static TrialOutcome Classify(TrialPlan plan, Answer answer, int rtMs,
                                            bool invalidated, int anticipationMs)
        {
            if (invalidated) return TrialOutcome.Invalidated;
            if (answer == Answer.None) return TrialOutcome.Omission;
            if (rtMs < anticipationMs) return TrialOutcome.Anticipation;

            if (plan.IsTarget)
                return answer == Answer.Yes ? TrialOutcome.Hit : TrialOutcome.Miss;

            return answer == Answer.Yes ? TrialOutcome.FalseAlarm : TrialOutcome.CorrectRejection;
        }

        /// <summary>Correct in the scoring sense: a hit or a correct rejection, nothing else.</summary>
        public bool IsCorrect =>
            Outcome == TrialOutcome.Hit || Outcome == TrialOutcome.CorrectRejection;

        /// <summary>
        /// Whether this trial contributes to accuracy and d-prime. Omissions, anticipations
        /// and invalidated trials are excluded from both.
        /// </summary>
        public bool CountsTowardValidPool =>
            Outcome == TrialOutcome.Hit || Outcome == TrialOutcome.Miss ||
            Outcome == TrialOutcome.FalseAlarm || Outcome == TrialOutcome.CorrectRejection;

        /// <summary>The snake_case string sent in telemetry.</summary>
        public string OutcomeCode
        {
            get
            {
                switch (Outcome)
                {
                    case TrialOutcome.Hit: return "hit";
                    case TrialOutcome.Miss: return "miss";
                    case TrialOutcome.FalseAlarm: return "false_alarm";
                    case TrialOutcome.CorrectRejection: return "correct_rejection";
                    case TrialOutcome.Omission: return "omission";
                    case TrialOutcome.Anticipation: return "anticipation";
                    default: return "invalidated";
                }
            }
        }

        /// <summary>The snake_case answer sent in telemetry. Null when no answer was given.</summary>
        public string AnswerCode =>
            Answer == Answer.Yes ? "yes" : Answer == Answer.No ? "no" : null;
    }
}
```

- [ ] **Step 5: Write the combo tracker**

Create `Assets/Scripts/Core/ComboTracker.cs`:

```csharp
namespace OneBack.Core
{
    /// <summary>
    /// Tracks consecutive correct answers. See spec section 7.1.
    ///
    /// This feeds the patient-facing game score only. Combo never touches the clinical
    /// score - two patients with the same accuracy must receive the same clinical number
    /// regardless of how their correct answers happened to be ordered.
    /// </summary>
    public sealed class ComboTracker
    {
        /// <summary>Consecutive correct answers required before the multiplier applies.</summary>
        public const int ComboThreshold = 5;

        public const double ComboMultiplier = 1.5;

        public int CurrentStreak { get; private set; }
        public int BestStreak { get; private set; }

        public void RegisterCorrect()
        {
            CurrentStreak++;
            if (CurrentStreak > BestStreak) BestStreak = CurrentStreak;
        }

        public void RegisterIncorrect()
        {
            CurrentStreak = 0;
        }

        public bool IsComboActive => CurrentStreak >= ComboThreshold;

        public double Multiplier => IsComboActive ? ComboMultiplier : 1.0;
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
```

Expected: all tests from Tasks 1-5 PASS (1 + 5 + 14 + 12 + 11 + 5 = 48 tests).

- [ ] **Step 7: Commit**

```bash
git add Assets/Scripts/Core/TrialResult.cs Assets/Scripts/Core/ComboTracker.cs Assets/Tests/EditMode/TrialResultTests.cs Assets/Tests/EditMode/ComboTrackerTests.cs
git commit -m "feat(core): add trial outcome classification and combo tracking" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 6: Game scorer

**Spec:** §7.1 (patient-facing points, anticipation penalty on wrong answers, floor at 0)

**Files:**
- Create: `Assets/Scripts/Core/GameScorer.cs`
- Test: `Assets/Tests/EditMode/GameScorerTests.cs`

**Interfaces:**
- Consumes: `TrialResult`, `ComboTracker`, `TierConfig` from Tasks 2 and 5
- Produces: `sealed class GameScorer` with constructor `GameScorer(TierConfig cfg)`, `int Apply(TrialResult result)`, `int TotalPoints`, `int DisplayPoints`, `int CurrentStreak`, `int BestStreak`, and `static int TheoreticalMaximum(TierConfig cfg)`

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/EditMode/GameScorerTests.cs`:

```csharp
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class GameScorerTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(2);

        private static TrialPlan Target() => new TrialPlan(1, false, true, false, 5, 5);
        private static TrialPlan NonTarget() => new TrialPlan(1, false, false, false, 5, 9);

        private TrialResult Result(TrialPlan plan, Answer answer, int rtMs, bool invalidated = false) =>
            new TrialResult(plan, answer, rtMs, invalidated, _cfg.AnticipationMs);

        [Test]
        public void CorrectSlowAnswer_EarnsBaseOnly()
        {
            var s = new GameScorer(_cfg);
            Assert.AreEqual(50, s.Apply(Result(Target(), Answer.Yes, 2000)));
        }

        [Test]
        public void CorrectFastAnswer_EarnsBasePlusSpeedBonus()
        {
            var s = new GameScorer(_cfg);
            Assert.AreEqual(70, s.Apply(Result(Target(), Answer.Yes, 900)));
        }

        [Test]
        public void SpeedBonusBoundary_IsInclusiveAtOneSecond()
        {
            Assert.AreEqual(70, new GameScorer(_cfg).Apply(Result(Target(), Answer.Yes, 1000)));
            Assert.AreEqual(50, new GameScorer(_cfg).Apply(Result(Target(), Answer.Yes, 1001)));
        }

        [Test]
        public void WrongAnswer_EarnsNothingAndResetsStreak()
        {
            var s = new GameScorer(_cfg);
            s.Apply(Result(Target(), Answer.Yes, 800));
            Assert.AreEqual(1, s.CurrentStreak);

            Assert.AreEqual(0, s.Apply(Result(Target(), Answer.No, 800)));
            Assert.AreEqual(0, s.CurrentStreak);
        }

        [Test]
        public void Omission_EarnsNothingAndResetsStreak()
        {
            var s = new GameScorer(_cfg);
            s.Apply(Result(Target(), Answer.Yes, 800));
            Assert.AreEqual(0, s.Apply(Result(Target(), Answer.None, -1)));
            Assert.AreEqual(0, s.CurrentStreak);
        }

        [Test]
        public void AnticipationOnACorrectAnswer_IsPenalised()
        {
            var s = new GameScorer(_cfg);
            Assert.AreEqual(-15, s.Apply(Result(Target(), Answer.Yes, 100)));
        }

        [Test]
        public void AnticipationOnAWrongAnswer_IsAlsoPenalised()
        {
            // This is the original spec's bug: the penalty sat behind an early return for
            // incorrect answers, so a wrong 50ms guess escaped it entirely.
            var s = new GameScorer(_cfg);
            Assert.AreEqual(-15, s.Apply(Result(Target(), Answer.No, 50)));
        }

        [Test]
        public void AnticipationResetsStreak()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 3; i++) s.Apply(Result(Target(), Answer.Yes, 800));
            s.Apply(Result(Target(), Answer.Yes, 20));
            Assert.AreEqual(0, s.CurrentStreak);
        }

        [Test]
        public void InvalidatedTrial_ScoresZeroAndLeavesTheStreakIntact()
        {
            // The patient was not at fault, so their streak must survive.
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 3; i++) s.Apply(Result(Target(), Answer.Yes, 800));
            Assert.AreEqual(0, s.Apply(Result(Target(), Answer.Yes, 800, invalidated: true)));
            Assert.AreEqual(3, s.CurrentStreak);
        }

        [Test]
        public void ComboMultiplierAppliesOnTheFifthConsecutiveCorrectAnswer()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(70, s.Apply(Result(Target(), Answer.Yes, 500)), $"trial {i + 1}");

            // Fifth: 70 * 1.5 = 105
            Assert.AreEqual(105, s.Apply(Result(Target(), Answer.Yes, 500)));
            // Sixth: combo still active
            Assert.AreEqual(105, s.Apply(Result(Target(), Answer.Yes, 500)));
        }

        [Test]
        public void ComboMultiplierAppliesToBaseOnlyScoresToo()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 4; i++) s.Apply(Result(Target(), Answer.Yes, 2000));
            Assert.AreEqual(75, s.Apply(Result(Target(), Answer.Yes, 2000)));  // 50 * 1.5
        }

        [Test]
        public void TotalPointsCanGoNegativeButDisplayPointsFloorsAtZero()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < 3; i++) s.Apply(Result(Target(), Answer.Yes, 40));
            Assert.AreEqual(-45, s.TotalPoints);
            Assert.AreEqual(0, s.DisplayPoints);
        }

        [Test]
        public void TheoreticalMaximumIs1960()
        {
            // 4 trials at 70, then 16 trials at 70 * 1.5 = 105.
            Assert.AreEqual(1960, GameScorer.TheoreticalMaximum(_cfg));
        }

        [Test]
        public void APerfectFastSessionReachesTheTheoreticalMaximum()
        {
            var s = new GameScorer(_cfg);
            for (int i = 0; i < _cfg.ScoredTrials; i++)
                s.Apply(Result(Target(), Answer.Yes, 400));

            Assert.AreEqual(GameScorer.TheoreticalMaximum(_cfg), s.TotalPoints);
        }

        [Test]
        public void ApplyWritesPointsAndStreakBackOntoTheResult()
        {
            var s = new GameScorer(_cfg);
            var r = Result(Target(), Answer.Yes, 500);
            s.Apply(r);
            Assert.AreEqual(70, r.PointsAwarded);
            Assert.AreEqual(1, r.ComboStreakAfter);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.GameScorerTests"
```

Expected: compile error — `GameScorer` does not exist.

- [ ] **Step 3: Write the implementation**

Create `Assets/Scripts/Core/GameScorer.cs`. This is stateful and sequential by design: the patient sees points the instant they answer, and the session total must come from the same object that produced those per-trial numbers. Two separate code paths computing the same score is how they drift apart.

```csharp
using System;
using System.Collections.Generic;

namespace OneBack.Core
{
    /// <summary>
    /// The patient-facing score. See spec section 7.1.
    ///
    /// Stateful and sequential on purpose: feedback is shown the moment a trial ends, and the
    /// session total must come from the same object that produced each trial's number.
    /// </summary>
    public sealed class GameScorer
    {
        public const int BasePoints = 50;
        public const int SpeedBonusPoints = 20;
        public const int AnticipationPenalty = -15;

        private readonly TierConfig _cfg;
        private readonly ComboTracker _combo = new ComboTracker();

        public GameScorer(TierConfig cfg)
        {
            _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
        }

        /// <summary>Raw running total. May be negative if the patient guesses repeatedly.</summary>
        public int TotalPoints { get; private set; }

        /// <summary>What the patient sees. Never negative.</summary>
        public int DisplayPoints => Math.Max(0, TotalPoints);

        public int CurrentStreak => _combo.CurrentStreak;
        public int BestStreak => _combo.BestStreak;

        /// <summary>
        /// Scores one trial, updates the streak, writes the result back onto
        /// <paramref name="result"/>, and returns the points for this trial.
        /// </summary>
        public int Apply(TrialResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));

            int points = ScoreTrial(result);

            TotalPoints += points;
            result.PointsAwarded = points;
            result.ComboStreakAfter = _combo.CurrentStreak;

            return points;
        }

        private int ScoreTrial(TrialResult result)
        {
            switch (result.Outcome)
            {
                // The patient never saw this trial. No points, and their streak survives -
                // penalising them for a browser event would be indefensible.
                case TrialOutcome.Invalidated:
                    return 0;

                // A sub-150ms tap is a guess. Penalised whether or not it landed correctly:
                // this is the case the original spec let through.
                case TrialOutcome.Anticipation:
                    _combo.RegisterIncorrect();
                    return AnticipationPenalty;

                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                {
                    _combo.RegisterCorrect();

                    int points = BasePoints;
                    if (result.ResponseTimeMs <= _cfg.FastAnswerMs) points += SpeedBonusPoints;

                    // Multiplier is read AFTER registering, so the fifth consecutive correct
                    // answer is itself multiplied.
                    return (int)(points * _combo.Multiplier);
                }

                // Miss, FalseAlarm, Omission.
                default:
                    _combo.RegisterIncorrect();
                    return 0;
            }
        }

        /// <summary>
        /// The score for a flawless, fast session: every trial correct inside the speed
        /// bonus window, with the combo engaging on trial 5.
        /// </summary>
        public static int TheoreticalMaximum(TierConfig cfg)
        {
            var scorer = new GameScorer(cfg);
            var perfectPlan = new TrialPlan(1, false, true, false, 0, 0);

            for (int i = 0; i < cfg.ScoredTrials; i++)
                scorer.Apply(new TrialResult(perfectPlan, Answer.Yes, 0 + cfg.AnticipationMs,
                                             false, cfg.AnticipationMs));

            return scorer.TotalPoints;
        }

        /// <summary>Convenience for scoring an already-collected block in order.</summary>
        public static GameScorer ScoreAll(TierConfig cfg, IEnumerable<TrialResult> trials)
        {
            var scorer = new GameScorer(cfg);
            foreach (var t in trials) scorer.Apply(t);
            return scorer;
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.GameScorerTests"
```

Expected: 15 tests, all PASS.

Note `TheoreticalMaximum` passes `cfg.AnticipationMs` as the reaction time — exactly at the anticipation boundary, which classifies as a real response and still earns the speed bonus. That is deliberate, and `AnticipationBoundary_IsExclusive` in Task 5 pins the behaviour it relies on.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Core/GameScorer.cs Assets/Tests/EditMode/GameScorerTests.cs
git commit -m "feat(core): add patient-facing game scorer with combo and anticipation penalty" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 7: Clinical scorer

**Spec:** §7.2 (counts, accuracy, d-prime, criterion, RT, lure rate, data quality), §7.3 (normalized score)

**Files:**
- Create: `Assets/Scripts/Core/ClinicalScorer.cs`
- Test: `Assets/Tests/EditMode/ClinicalScorerTests.cs`

**Interfaces:**
- Consumes: `TrialResult`, `TierConfig`, `SignalDetection` from Tasks 2, 4, 5
- Produces:
  - `sealed class ClinicalSummary` with `int Hits, Misses, FalseAlarms, CorrectRejections, Omissions, Anticipations, Invalidated, ValidTrials`, `double AccuracyPercent, DPrime, CriterionC, MeanRtMs, MedianRtMs`, `double? LureFalseAlarmRate`, `int NormalizedScore`, `string DataQuality`
  - `static class ClinicalScorer` with `ClinicalSummary Compute(TierConfig cfg, IReadOnlyList<TrialResult> scoredTrials)`

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/EditMode/ClinicalScorerTests.cs`:

```csharp
using System.Collections.Generic;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class ClinicalScorerTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(2);

        private TrialResult Make(bool isTarget, Answer answer, int rtMs,
                                 bool invalidated = false, bool isLure = false)
        {
            var plan = new TrialPlan(1, false, isTarget, isLure,
                                     referenceCardIndex: 3,
                                     probeCardIndex: isTarget ? 3 : 8);
            return new TrialResult(plan, answer, rtMs, invalidated, _cfg.AnticipationMs);
        }

        /// <summary>The spec's worked example: 5 hits, 1 miss, 2 false alarms, 12 correct rejections.</summary>
        private List<TrialResult> WorkedExample()
        {
            var list = new List<TrialResult>();
            for (int i = 0; i < 5; i++) list.Add(Make(true, Answer.Yes, 800));
            list.Add(Make(true, Answer.No, 900));
            for (int i = 0; i < 2; i++) list.Add(Make(false, Answer.Yes, 950));
            for (int i = 0; i < 12; i++) list.Add(Make(false, Answer.No, 900));
            return list;
        }

        [Test]
        public void CountsEachBucketCorrectly()
        {
            var s = ClinicalScorer.Compute(_cfg, WorkedExample());
            Assert.AreEqual(5, s.Hits);
            Assert.AreEqual(1, s.Misses);
            Assert.AreEqual(2, s.FalseAlarms);
            Assert.AreEqual(12, s.CorrectRejections);
            Assert.AreEqual(0, s.Omissions);
            Assert.AreEqual(0, s.Anticipations);
            Assert.AreEqual(0, s.Invalidated);
            Assert.AreEqual(20, s.ValidTrials);
        }

        [Test]
        public void WorkedExampleReproducesTheSpecNumbers()
        {
            var s = ClinicalScorer.Compute(_cfg, WorkedExample());
            Assert.AreEqual(85.0, s.AccuracyPercent, 0.01);
            Assert.AreEqual(1.76, s.DPrime, 0.005);
            Assert.AreEqual(0.09, s.CriterionC, 0.005);
            Assert.AreEqual(66, s.NormalizedScore);
            Assert.AreEqual("ok", s.DataQuality);
        }

        [Test]
        public void AccuracyExcludesOmissionsFromBothNumeratorAndDenominator()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 800),    // hit
                Make(false, Answer.No, 800),    // correct rejection
                Make(true, Answer.None, -1)     // omission - must not count as a failure
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(2, s.ValidTrials);
            Assert.AreEqual(100.0, s.AccuracyPercent, 0.01);
            Assert.AreEqual(1, s.Omissions);
        }

        [Test]
        public void AccuracyExcludesAnticipationsAndInvalidatedTrials()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 800),
                Make(false, Answer.No, 800),
                Make(true, Answer.Yes, 40),                      // anticipation
                Make(false, Answer.Yes, 800, invalidated: true)  // invalidated
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(2, s.ValidTrials);
            Assert.AreEqual(100.0, s.AccuracyPercent, 0.01);
            Assert.AreEqual(1, s.Anticipations);
            Assert.AreEqual(1, s.Invalidated);
        }

        [Test]
        public void DPrimeUsesValidCountsNotDesignCounts()
        {
            // 3 targets answered, 3 omitted. d-prime must be computed over the 3 valid targets.
            var trials = new List<TrialResult>();
            for (int i = 0; i < 3; i++) trials.Add(Make(true, Answer.Yes, 800));
            for (int i = 0; i < 3; i++) trials.Add(Make(true, Answer.None, -1));
            for (int i = 0; i < 14; i++) trials.Add(Make(false, Answer.No, 800));

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(SignalDetection.DPrime(3, 3, 0, 14), s.DPrime, 1e-9);
        }

        [Test]
        public void MeanAndMedianRtCoverCorrectTrialsOnly()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 400),    // hit, counted
                Make(false, Answer.No, 600),    // correct rejection, counted
                Make(false, Answer.No, 800),    // correct rejection, counted
                Make(true, Answer.No, 5000),    // miss, excluded
                Make(false, Answer.Yes, 4000),  // false alarm, excluded
                Make(true, Answer.None, -1)     // omission, excluded
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(600.0, s.MeanRtMs, 0.01);
            Assert.AreEqual(600.0, s.MedianRtMs, 0.01);
        }

        [Test]
        public void MedianOfAnEvenCountAveragesTheMiddleTwo()
        {
            var trials = new List<TrialResult>
            {
                Make(true, Answer.Yes, 200),
                Make(true, Answer.Yes, 400),
                Make(true, Answer.Yes, 600),
                Make(true, Answer.Yes, 1000)
            };

            var s = ClinicalScorer.Compute(_cfg, trials);
            Assert.AreEqual(500.0, s.MedianRtMs, 0.01);
        }

        [Test]
        public void LureFalseAlarmRateIsNullWhenThereAreNoLures()
        {
            Assert.IsNull(ClinicalScorer.Compute(_cfg, WorkedExample()).LureFalseAlarmRate);
        }

        [Test]
        public void LureFalseAlarmRateCountsOnlyLureTrials()
        {
            var trials = new List<TrialResult>
            {
                Make(false, Answer.Yes, 800, isLure: true),  // lure false alarm
                Make(false, Answer.No, 800, isLure: true),   // lure correct rejection
                Make(false, Answer.Yes, 800)                 // ordinary false alarm, ignored here
            };

            var s = ClinicalScorer.Compute(TierConfig.ForTier(3), trials);
            Assert.AreEqual(0.5, s.LureFalseAlarmRate.Value, 1e-9);
        }

        [Test]
        public void DataQualityDropsToLowAboveTwentyFivePercentUnusableTrials()
        {
            // 20 trials, 6 unusable = 30%.
            var trials = new List<TrialResult>();
            for (int i = 0; i < 14; i++) trials.Add(Make(false, Answer.No, 800));
            for (int i = 0; i < 3; i++) trials.Add(Make(true, Answer.None, -1));
            for (int i = 0; i < 2; i++) trials.Add(Make(true, Answer.Yes, 30));
            trials.Add(Make(true, Answer.Yes, 800, invalidated: true));

            Assert.AreEqual("low", ClinicalScorer.Compute(_cfg, trials).DataQuality);
        }

        [Test]
        public void DataQualityStaysOkAtExactlyTwentyFivePercent()
        {
            // 20 trials, 5 unusable = 25%, which is not "exceeds 25%".
            var trials = new List<TrialResult>();
            for (int i = 0; i < 15; i++) trials.Add(Make(false, Answer.No, 800));
            for (int i = 0; i < 5; i++) trials.Add(Make(true, Answer.None, -1));

            Assert.AreEqual("ok", ClinicalScorer.Compute(_cfg, trials).DataQuality);
        }

        [Test]
        public void NormalizedScoreIsClampedToZeroAndOneHundred()
        {
            var allWrong = new List<TrialResult>();
            for (int i = 0; i < 6; i++) allWrong.Add(Make(true, Answer.No, 800));
            for (int i = 0; i < 14; i++) allWrong.Add(Make(false, Answer.Yes, 800));

            var low = ClinicalScorer.Compute(_cfg, allWrong);
            Assert.GreaterOrEqual(low.NormalizedScore, 0);

            var allRight = new List<TrialResult>();
            for (int i = 0; i < 6; i++) allRight.Add(Make(true, Answer.Yes, 800));
            for (int i = 0; i < 14; i++) allRight.Add(Make(false, Answer.No, 800));

            var high = ClinicalScorer.Compute(_cfg, allRight);
            Assert.AreEqual(100, high.NormalizedScore);
        }

        [Test]
        public void AnEmptyOrFullyUnusableSessionDoesNotThrow()
        {
            var s = ClinicalScorer.Compute(_cfg, new List<TrialResult>());
            Assert.AreEqual(0, s.ValidTrials);
            Assert.AreEqual(0.0, s.AccuracyPercent, 1e-9);
            Assert.AreEqual(0, s.NormalizedScore);
            Assert.AreEqual("low", s.DataQuality);
            Assert.AreEqual(0.0, s.MeanRtMs, 1e-9);
        }

        [Test]
        public void PracticeTrialsAreRejectedByTheScorer()
        {
            var practicePlan = new TrialPlan(1, isPractice: true, isTarget: true, isLure: false,
                                             referenceCardIndex: 1, probeCardIndex: 1);
            var trials = new List<TrialResult>
            {
                new TrialResult(practicePlan, Answer.Yes, 800, false, _cfg.AnticipationMs)
            };

            Assert.Throws<System.ArgumentException>(() => ClinicalScorer.Compute(_cfg, trials));
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.ClinicalScorerTests"
```

Expected: compile error — `ClinicalScorer` and `ClinicalSummary` do not exist.

- [ ] **Step 3: Write the implementation**

Create `Assets/Scripts/Core/ClinicalScorer.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBack.Core
{
    /// <summary>The platform-facing result of one session. See spec section 7.2.</summary>
    public sealed class ClinicalSummary
    {
        public int Hits { get; set; }
        public int Misses { get; set; }
        public int FalseAlarms { get; set; }
        public int CorrectRejections { get; set; }
        public int Omissions { get; set; }
        public int Anticipations { get; set; }
        public int Invalidated { get; set; }

        /// <summary>Trials contributing to accuracy and d-prime.</summary>
        public int ValidTrials { get; set; }

        public double AccuracyPercent { get; set; }
        public double DPrime { get; set; }
        public double CriterionC { get; set; }
        public double MeanRtMs { get; set; }
        public double MedianRtMs { get; set; }

        /// <summary>Null when the tier schedules no lures.</summary>
        public double? LureFalseAlarmRate { get; set; }

        public int NormalizedScore { get; set; }

        /// <summary>"ok" or "low".</summary>
        public string DataQuality { get; set; }
    }

    /// <summary>
    /// Computes the clinical result. Deliberately knows nothing about points, combo or
    /// speed bonuses - see spec section 7. Two patients with the same accuracy must get the
    /// same number here regardless of how their correct answers were ordered.
    /// </summary>
    public static class ClinicalScorer
    {
        /// <summary>Weight given to d-prime in the normalized score. See spec 7.3.</summary>
        private const double DPrimeWeight = 0.6;
        private const double AccuracyWeight = 0.4;

        /// <summary>Above this share of unusable trials the session is flagged.</summary>
        private const double DataQualityThreshold = 0.25;

        public static ClinicalSummary Compute(TierConfig cfg, IReadOnlyList<TrialResult> scoredTrials)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (scoredTrials == null) throw new ArgumentNullException(nameof(scoredTrials));

            if (scoredTrials.Any(t => t.Plan.IsPractice))
                throw new ArgumentException(
                    "Practice trials must be filtered out before clinical scoring.",
                    nameof(scoredTrials));

            var s = new ClinicalSummary
            {
                Hits = scoredTrials.Count(t => t.Outcome == TrialOutcome.Hit),
                Misses = scoredTrials.Count(t => t.Outcome == TrialOutcome.Miss),
                FalseAlarms = scoredTrials.Count(t => t.Outcome == TrialOutcome.FalseAlarm),
                CorrectRejections = scoredTrials.Count(t => t.Outcome == TrialOutcome.CorrectRejection),
                Omissions = scoredTrials.Count(t => t.Outcome == TrialOutcome.Omission),
                Anticipations = scoredTrials.Count(t => t.Outcome == TrialOutcome.Anticipation),
                Invalidated = scoredTrials.Count(t => t.Outcome == TrialOutcome.Invalidated)
            };

            int validTargets = s.Hits + s.Misses;
            int validNonTargets = s.FalseAlarms + s.CorrectRejections;
            s.ValidTrials = validTargets + validNonTargets;

            s.AccuracyPercent = s.ValidTrials == 0
                ? 0.0
                : (s.Hits + s.CorrectRejections) * 100.0 / s.ValidTrials;

            if (s.ValidTrials == 0)
            {
                s.DPrime = 0.0;
                s.CriterionC = 0.0;
            }
            else
            {
                s.DPrime = SignalDetection.DPrime(s.Hits, validTargets, s.FalseAlarms, validNonTargets);
                s.CriterionC = SignalDetection.Criterion(s.Hits, validTargets, s.FalseAlarms, validNonTargets);
            }

            var correctRts = scoredTrials
                .Where(t => t.IsCorrect)
                .Select(t => (double)t.ResponseTimeMs)
                .OrderBy(x => x)
                .ToList();

            s.MeanRtMs = correctRts.Count == 0 ? 0.0 : correctRts.Average();
            s.MedianRtMs = Median(correctRts);

            s.LureFalseAlarmRate = ComputeLureFalseAlarmRate(scoredTrials);

            // Normalised against the DESIGN ceiling, not this session's. A session with
            // omissions has fewer valid trials and a lower natural ceiling; normalising
            // against that would reward the patient who responded least.
            double ceiling = SignalDetection.DesignCeiling(cfg.TargetCount, cfg.NonTargetCount);
            double raw = DPrimeWeight * (s.DPrime / ceiling)
                       + AccuracyWeight * (s.AccuracyPercent / 100.0);
            s.NormalizedScore = (int)Math.Round(Clamp(raw, 0.0, 1.0) * 100.0,
                                                MidpointRounding.AwayFromZero);

            int unusable = s.Omissions + s.Anticipations + s.Invalidated;
            int total = scoredTrials.Count;
            s.DataQuality = total == 0 || unusable > total * DataQualityThreshold ? "low" : "ok";

            return s;
        }

        private static double? ComputeLureFalseAlarmRate(IReadOnlyList<TrialResult> trials)
        {
            var lures = trials.Where(t => t.Plan.IsLure && t.CountsTowardValidPool).ToList();
            if (lures.Count == 0) return null;
            return lures.Count(t => t.Outcome == TrialOutcome.FalseAlarm) / (double)lures.Count;
        }

        private static double Median(IReadOnlyList<double> sorted)
        {
            if (sorted.Count == 0) return 0.0;
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 1
                ? sorted[mid]
                : (sorted[mid - 1] + sorted[mid]) / 2.0;
        }

        private static double Clamp(double v, double min, double max) =>
            v < min ? min : v > max ? max : v;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testClass: "OneBack.Core.Tests.ClinicalScorerTests"
```

Expected: 14 tests, all PASS.

`WorkedExampleReproducesTheSpecNumbers` is the important one — it pins this implementation to the arithmetic written into spec §9.1, so a future change to the formula fails loudly rather than silently altering every patient's clinical record.

- [ ] **Step 5: Run the whole Core suite**

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
```

Expected: 78 tests, all PASS, in under ~10 seconds.

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Core/ClinicalScorer.cs Assets/Tests/EditMode/ClinicalScorerTests.cs
git commit -m "feat(core): add clinical scorer with d-prime, criterion and data quality" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 8: Query string parsing and telemetry DTOs

**Spec:** §5 (patient context from URL params), §9.1 (payload shape)

Both are pure logic, so both live in `Core` and are tested without Unity.

**Files:**
- Create: `Assets/Scripts/Core/QueryStringParser.cs`
- Create: `Assets/Scripts/Core/SessionPayload.cs`
- Test: `Assets/Tests/EditMode/QueryStringParserTests.cs`
- Test: `Assets/Tests/EditMode/SessionPayloadTests.cs`

**Interfaces:**
- Consumes: `ClinicalSummary`, `TrialResult`, `TierConfig` from Tasks 2, 5, 7
- Produces:
  - `static class QueryStringParser` with `IReadOnlyDictionary<string, string> Parse(string query)` and `string GetOrNull(IReadOnlyDictionary<string,string> q, string key)`
  - `sealed class SessionPayload`, `sealed class TrialDto`, `sealed class GameScoreDto`, `sealed class ClientDto`, `sealed class ClinicalDto` — all with `[JsonProperty]` snake_case names
  - `static class PayloadBuilder` with `SessionPayload Build(SessionPayloadInput input)`
  - `sealed class SessionPayloadInput` with `string SessionId, PatientId; int Tier; bool TierDefaulted; TierConfig Config; int Seed; DateTime StartedAt, EndedAt; string SessionStatus; string AppVersion; IReadOnlyList<TrialResult> AllTrials; int TotalPoints, BestStreak`

- [ ] **Step 1: Write the failing query string tests**

Create `Assets/Tests/EditMode/QueryStringParserTests.cs`:

```csharp
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class QueryStringParserTests
    {
        [Test]
        public void ParsesASimpleQuery()
        {
            var q = QueryStringParser.Parse("?patient_id=abc123&tier=2");
            Assert.AreEqual("abc123", q["patient_id"]);
            Assert.AreEqual("2", q["tier"]);
        }

        [Test]
        public void LeadingQuestionMarkIsOptional()
        {
            var q = QueryStringParser.Parse("patient_id=abc123");
            Assert.AreEqual("abc123", q["patient_id"]);
        }

        [Test]
        public void DecodesPercentEncodingAndPlusSigns()
        {
            var q = QueryStringParser.Parse("?name=John%20Doe&other=a+b");
            Assert.AreEqual("John Doe", q["name"]);
            Assert.AreEqual("a b", q["other"]);
        }

        [Test]
        public void KeysAreCaseInsensitive()
        {
            var q = QueryStringParser.Parse("?Patient_ID=abc");
            Assert.AreEqual("abc", q["patient_id"]);
        }

        [Test]
        public void HandlesEmptyAndNullInput()
        {
            Assert.AreEqual(0, QueryStringParser.Parse(null).Count);
            Assert.AreEqual(0, QueryStringParser.Parse("").Count);
            Assert.AreEqual(0, QueryStringParser.Parse("?").Count);
        }

        [Test]
        public void IgnoresMalformedFragmentsWithoutThrowing()
        {
            var q = QueryStringParser.Parse("?good=1&&=2&novalue&=&also=3");
            Assert.AreEqual("1", q["good"]);
            Assert.AreEqual("3", q["also"]);
            Assert.IsFalse(q.ContainsKey(""));
        }

        [Test]
        public void ValueContainingAnEqualsSignIsPreserved()
        {
            var q = QueryStringParser.Parse("?token=abc=def=ghi");
            Assert.AreEqual("abc=def=ghi", q["token"]);
        }

        [Test]
        public void GetOrNullReturnsNullForMissingOrBlankValues()
        {
            var q = QueryStringParser.Parse("?a=1&b=");
            Assert.AreEqual("1", QueryStringParser.GetOrNull(q, "a"));
            Assert.IsNull(QueryStringParser.GetOrNull(q, "b"));
            Assert.IsNull(QueryStringParser.GetOrNull(q, "missing"));
        }
    }
}
```

- [ ] **Step 2: Write the failing payload tests**

Create `Assets/Tests/EditMode/SessionPayloadTests.cs`:

```csharp
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class SessionPayloadTests
    {
        private TierConfig _cfg;

        [SetUp]
        public void SetUp() => _cfg = TierConfig.ForTier(3);

        private TrialResult Trial(bool isPractice, bool isTarget, bool isLure, Answer answer, int rt)
        {
            var plan = new TrialPlan(1, isPractice, isTarget, isLure, 9, isTarget ? 9 : 13);
            var r = new TrialResult(plan, answer, rt, false, _cfg.AnticipationMs);
            r.PointsAwarded = 50;
            r.ComboStreakAfter = 1;
            return r;
        }

        private SessionPayloadInput Input(IReadOnlyList<TrialResult> trials) => new SessionPayloadInput
        {
            SessionId = "11111111-2222-3333-4444-555555555555",
            PatientId = "b2d4f6a8",
            Tier = 3,
            TierDefaulted = false,
            Config = _cfg,
            Seed = 483920175,
            StartedAt = new DateTime(2026, 8, 15, 10, 0, 0, DateTimeKind.Utc),
            EndedAt = new DateTime(2026, 8, 15, 10, 2, 30, DateTimeKind.Utc),
            SessionStatus = "completed",
            AppVersion = "1.0.0",
            AllTrials = trials,
            TotalPoints = 1340,
            BestStreak = 7
        };

        [Test]
        public void PayloadCarriesSessionIdentityAndTierSemantics()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, false, false, Answer.No, 487)
            }));

            Assert.AreEqual("ONE_BACK_TASK", p.GameCode);
            Assert.AreEqual(3, p.DifficultyTier);
            Assert.AreEqual(2, p.NBack);
            Assert.AreEqual("single_card", p.Presentation);
            Assert.AreEqual(483920175, p.SequenceSeed);
            Assert.AreEqual(16, p.Client.RtResolutionMs);
            Assert.AreEqual("webgl", p.Client.Platform);
        }

        [Test]
        public void TierOneReportsReshowReferencePresentation()
        {
            var input = Input(new List<TrialResult>());
            input.Tier = 1;
            input.Config = TierConfig.ForTier(1);
            Assert.AreEqual("reshow_reference", PayloadBuilder.Build(input).Presentation);
        }

        [Test]
        public void PracticeTrialsAppearInTrialsButAreExcludedFromClinicalScoring()
        {
            var trials = new List<TrialResult>
            {
                Trial(true,  true,  false, Answer.Yes, 900),   // practice
                Trial(false, true,  false, Answer.Yes, 800),   // scored hit
                Trial(false, false, false, Answer.No,  700)    // scored correct rejection
            };

            var p = PayloadBuilder.Build(Input(trials));

            Assert.AreEqual(3, p.Trials.Count, "all trials are transmitted");
            Assert.AreEqual(1, p.Clinical.Hits, "only scored trials reach the clinical block");
            Assert.AreEqual(1, p.Clinical.CorrectRejections);
            Assert.AreEqual(2, p.Clinical.ValidTrials);
        }

        [Test]
        public void TrialDtoCarriesEveryPerTrialFlag()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, false, true, Answer.Yes, 300)
            }));

            var t = p.Trials[0];
            Assert.IsFalse(t.IsPractice);
            Assert.IsFalse(t.IsTarget);
            Assert.IsTrue(t.IsLure);
            Assert.AreEqual("yes", t.PlayerAnswer);
            Assert.AreEqual("false_alarm", t.Outcome);
            Assert.AreEqual(300, t.ResponseTimeMs);
        }

        [Test]
        public void OmittedTrialSerialisesANullAnswer()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, true, false, Answer.None, -1)
            }));

            Assert.IsNull(p.Trials[0].PlayerAnswer);
            Assert.AreEqual("omission", p.Trials[0].Outcome);
        }

        [Test]
        public void GameScoreBlockCarriesTotalAndTheoreticalMaximum()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>()));
            Assert.AreEqual(1340, p.GameScore.TotalPoints);
            Assert.AreEqual(1960, p.GameScore.MaxPossible);
            Assert.AreEqual(7, p.GameScore.BestStreak);
        }

        [Test]
        public void SerialisesToSnakeCaseJson()
        {
            var p = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, false, false, Answer.No, 487)
            }));

            var o = JObject.Parse(JsonConvert.SerializeObject(p));

            Assert.IsNotNull(o["session_id"]);
            Assert.IsNotNull(o["patient_id"]);
            Assert.IsNotNull(o["game_code"]);
            Assert.IsNotNull(o["difficulty_tier"]);
            Assert.IsNotNull(o["n_back"]);
            Assert.IsNotNull(o["sequence_seed"]);
            Assert.IsNotNull(o["client"]["rt_resolution_ms"]);
            Assert.IsNotNull(o["trials"][0]["is_lure"]);
            Assert.IsNotNull(o["trials"][0]["response_time_ms"]);
            Assert.IsNotNull(o["game_score"]["total_points"]);
            Assert.IsNotNull(o["clinical"]["d_prime"]);
            Assert.IsNotNull(o["clinical"]["normalized_score"]);
            Assert.IsNotNull(o["clinical"]["data_quality"]);
        }

        [Test]
        public void TierDefaultedFlagIsOmittedWhenFalseAndPresentWhenTrue()
        {
            var normal = JObject.Parse(JsonConvert.SerializeObject(
                PayloadBuilder.Build(Input(new List<TrialResult>()))));
            Assert.IsNull(normal["tier_defaulted"]);

            var input = Input(new List<TrialResult>());
            input.TierDefaulted = true;
            var defaulted = JObject.Parse(JsonConvert.SerializeObject(PayloadBuilder.Build(input)));
            Assert.AreEqual(true, defaulted["tier_defaulted"].Value<bool>());
        }

        [Test]
        public void RoundTripsThroughJsonWithoutLoss()
        {
            var original = PayloadBuilder.Build(Input(new List<TrialResult>
            {
                Trial(false, true, false, Answer.Yes, 640)
            }));

            var json = JsonConvert.SerializeObject(original);
            var restored = JsonConvert.DeserializeObject<SessionPayload>(json);

            Assert.AreEqual(original.SessionId, restored.SessionId);
            Assert.AreEqual(original.SequenceSeed, restored.SequenceSeed);
            Assert.AreEqual(original.Trials.Count, restored.Trials.Count);
            Assert.AreEqual(original.Trials[0].Outcome, restored.Trials[0].Outcome);
            Assert.AreEqual(original.Clinical.NormalizedScore, restored.Clinical.NormalizedScore);
        }
    }
}
```

- [ ] **Step 3: Run both test classes to verify they fail**

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
```

Expected: compile errors — `QueryStringParser`, `SessionPayload` and `PayloadBuilder` do not exist.

- [ ] **Step 4: Write the query string parser**

Create `Assets/Scripts/Core/QueryStringParser.cs`. Written by hand rather than using `System.Web` (unavailable) or `UnityWebRequest.UnEscapeURL` (would drag in the engine and break `noEngineReferences`).

```csharp
using System;
using System.Collections.Generic;
using System.Text;

namespace OneBack.Core
{
    /// <summary>
    /// Parses a browser query string into key/value pairs.
    ///
    /// Hand-rolled because System.Web is unavailable and UnityWebRequest.UnEscapeURL would
    /// pull UnityEngine into Core, breaking the noEngineReferences constraint that makes
    /// this assembly unit-testable.
    ///
    /// Malformed fragments are skipped rather than throwing - a mangled URL must never stop
    /// a patient from reaching the game.
    /// </summary>
    public static class QueryStringParser
    {
        public static IReadOnlyDictionary<string, string> Parse(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return result;

            if (query[0] == '?') query = query.Substring(1);
            if (query.Length == 0) return result;

            foreach (var pair in query.Split('&'))
            {
                if (pair.Length == 0) continue;

                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;   // no key, or no '=' at all

                string key = Decode(pair.Substring(0, eq));
                string value = Decode(pair.Substring(eq + 1));

                if (key.Length == 0) continue;
                result[key] = value;
            }

            return result;
        }

        /// <summary>Returns the value, or null when absent or blank.</summary>
        public static string GetOrNull(IReadOnlyDictionary<string, string> query, string key)
        {
            if (query == null || key == null) return null;
            if (!query.TryGetValue(key, out var value)) return null;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static string Decode(string s)
        {
            var sb = new StringBuilder(s.Length);

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];

                if (c == '+')
                {
                    sb.Append(' ');
                }
                else if (c == '%' && i + 2 < s.Length &&
                         TryHex(s[i + 1], out int hi) && TryHex(s[i + 2], out int lo))
                {
                    sb.Append((char)((hi << 4) | lo));
                    i += 2;
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        private static bool TryHex(char c, out int value)
        {
            if (c >= '0' && c <= '9') { value = c - '0'; return true; }
            if (c >= 'a' && c <= 'f') { value = c - 'a' + 10; return true; }
            if (c >= 'A' && c <= 'F') { value = c - 'A' + 10; return true; }
            value = 0;
            return false;
        }
    }
}
```

- [ ] **Step 5: Write the payload DTOs and builder**

Create `Assets/Scripts/Core/SessionPayload.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace OneBack.Core
{
    public sealed class ClientDto
    {
        [JsonProperty("platform")] public string Platform { get; set; }
        [JsonProperty("rt_resolution_ms")] public int RtResolutionMs { get; set; }
        [JsonProperty("app_version")] public string AppVersion { get; set; }
    }

    public sealed class TrialDto
    {
        [JsonProperty("sequence_no")] public int SequenceNo { get; set; }
        [JsonProperty("is_practice")] public bool IsPractice { get; set; }
        [JsonProperty("is_target")] public bool IsTarget { get; set; }
        [JsonProperty("is_lure")] public bool IsLure { get; set; }
        [JsonProperty("reference_card")] public string ReferenceCard { get; set; }
        [JsonProperty("probe_card")] public string ProbeCard { get; set; }
        [JsonProperty("player_answer")] public string PlayerAnswer { get; set; }
        [JsonProperty("outcome")] public string Outcome { get; set; }
        [JsonProperty("response_time_ms")] public int ResponseTimeMs { get; set; }
        [JsonProperty("display_time_ms")] public int DisplayTimeMs { get; set; }
        [JsonProperty("points_awarded")] public int PointsAwarded { get; set; }
        [JsonProperty("combo_streak")] public int ComboStreak { get; set; }
        [JsonProperty("occurred_at")] public DateTime OccurredAt { get; set; }
    }

    public sealed class GameScoreDto
    {
        [JsonProperty("total_points")] public int TotalPoints { get; set; }
        [JsonProperty("max_possible")] public int MaxPossible { get; set; }
        [JsonProperty("best_streak")] public int BestStreak { get; set; }
    }

    public sealed class ClinicalDto
    {
        [JsonProperty("hits")] public int Hits { get; set; }
        [JsonProperty("misses")] public int Misses { get; set; }
        [JsonProperty("false_alarms")] public int FalseAlarms { get; set; }
        [JsonProperty("correct_rejections")] public int CorrectRejections { get; set; }
        [JsonProperty("omissions")] public int Omissions { get; set; }
        [JsonProperty("anticipations")] public int Anticipations { get; set; }
        [JsonProperty("invalidated")] public int Invalidated { get; set; }
        [JsonProperty("valid_trials")] public int ValidTrials { get; set; }
        [JsonProperty("accuracy_percent")] public double AccuracyPercent { get; set; }
        [JsonProperty("d_prime")] public double DPrime { get; set; }
        [JsonProperty("criterion_c")] public double CriterionC { get; set; }
        [JsonProperty("mean_rt_ms")] public double MeanRtMs { get; set; }
        [JsonProperty("median_rt_ms")] public double MedianRtMs { get; set; }

        [JsonProperty("lure_false_alarm_rate", NullValueHandling = NullValueHandling.Ignore)]
        public double? LureFalseAlarmRate { get; set; }

        [JsonProperty("normalized_score")] public int NormalizedScore { get; set; }
        [JsonProperty("data_quality")] public string DataQuality { get; set; }
    }

    public sealed class SessionPayload
    {
        [JsonProperty("session_id")] public string SessionId { get; set; }
        [JsonProperty("patient_id")] public string PatientId { get; set; }
        [JsonProperty("game_code")] public string GameCode { get; set; }
        [JsonProperty("difficulty_tier")] public int DifficultyTier { get; set; }

        [JsonProperty("tier_defaulted", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool TierDefaulted { get; set; }

        [JsonProperty("n_back")] public int NBack { get; set; }
        [JsonProperty("presentation")] public string Presentation { get; set; }
        [JsonProperty("sequence_seed")] public int SequenceSeed { get; set; }
        [JsonProperty("started_at")] public DateTime StartedAt { get; set; }
        [JsonProperty("ended_at")] public DateTime EndedAt { get; set; }
        [JsonProperty("session_status")] public string SessionStatus { get; set; }
        [JsonProperty("client")] public ClientDto Client { get; set; }
        [JsonProperty("trials")] public List<TrialDto> Trials { get; set; }
        [JsonProperty("game_score")] public GameScoreDto GameScore { get; set; }
        [JsonProperty("clinical")] public ClinicalDto Clinical { get; set; }
    }

    /// <summary>Everything the builder needs. Assembled by SessionController at session end.</summary>
    public sealed class SessionPayloadInput
    {
        public string SessionId { get; set; }
        public string PatientId { get; set; }
        public int Tier { get; set; }
        public bool TierDefaulted { get; set; }
        public TierConfig Config { get; set; }
        public int Seed { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime EndedAt { get; set; }

        /// <summary>"completed" or "abandoned".</summary>
        public string SessionStatus { get; set; }

        public string AppVersion { get; set; }

        /// <summary>Practice and scored trials, in the order they were run.</summary>
        public IReadOnlyList<TrialResult> AllTrials { get; set; }

        public int TotalPoints { get; set; }
        public int BestStreak { get; set; }

        /// <summary>
        /// Maps a deck index to its display name for telemetry. Injected because Core cannot
        /// see sprites. Defaults to the raw index when not supplied.
        /// </summary>
        public Func<int, string> CardNamer { get; set; }
    }

    /// <summary>
    /// Assembles the outbound payload. Practice trials are transmitted but never reach the
    /// clinical block - see spec section 9.1.
    /// </summary>
    public static class PayloadBuilder
    {
        /// <summary>Browser frame-locked timing. The data states its own precision.</summary>
        public const int WebGlRtResolutionMs = 16;

        public static SessionPayload Build(SessionPayloadInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.Config == null) throw new ArgumentNullException(nameof(input.Config));

            var trials = input.AllTrials ?? new List<TrialResult>();
            var namer = input.CardNamer ?? (i => i.ToString());

            var scored = trials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(input.Config, scored);

            return new SessionPayload
            {
                SessionId = input.SessionId,
                PatientId = input.PatientId,
                GameCode = "ONE_BACK_TASK",
                DifficultyTier = input.Tier,
                TierDefaulted = input.TierDefaulted,
                NBack = input.Config.NBack,
                Presentation = input.Config.Presentation == PresentationMode.SingleCard
                    ? "single_card"
                    : "reshow_reference",
                SequenceSeed = input.Seed,
                StartedAt = input.StartedAt,
                EndedAt = input.EndedAt,
                SessionStatus = input.SessionStatus,

                Client = new ClientDto
                {
                    Platform = "webgl",
                    RtResolutionMs = WebGlRtResolutionMs,
                    AppVersion = input.AppVersion
                },

                Trials = trials.Select(t => new TrialDto
                {
                    SequenceNo = t.Plan.SequenceNo,
                    IsPractice = t.Plan.IsPractice,
                    IsTarget = t.Plan.IsTarget,
                    IsLure = t.Plan.IsLure,
                    ReferenceCard = namer(t.Plan.ReferenceCardIndex),
                    ProbeCard = namer(t.Plan.ProbeCardIndex),
                    PlayerAnswer = t.AnswerCode,
                    Outcome = t.OutcomeCode,
                    ResponseTimeMs = t.ResponseTimeMs,
                    DisplayTimeMs = input.Config.ProbeMs,
                    PointsAwarded = t.PointsAwarded,
                    ComboStreak = t.ComboStreakAfter,
                    OccurredAt = input.StartedAt
                }).ToList(),

                GameScore = new GameScoreDto
                {
                    TotalPoints = input.TotalPoints,
                    MaxPossible = GameScorer.TheoreticalMaximum(input.Config),
                    BestStreak = input.BestStreak
                },

                Clinical = new ClinicalDto
                {
                    Hits = clinical.Hits,
                    Misses = clinical.Misses,
                    FalseAlarms = clinical.FalseAlarms,
                    CorrectRejections = clinical.CorrectRejections,
                    Omissions = clinical.Omissions,
                    Anticipations = clinical.Anticipations,
                    Invalidated = clinical.Invalidated,
                    ValidTrials = clinical.ValidTrials,
                    AccuracyPercent = clinical.AccuracyPercent,
                    DPrime = clinical.DPrime,
                    CriterionC = clinical.CriterionC,
                    MeanRtMs = clinical.MeanRtMs,
                    MedianRtMs = clinical.MedianRtMs,
                    LureFalseAlarmRate = clinical.LureFalseAlarmRate,
                    NormalizedScore = clinical.NormalizedScore,
                    DataQuality = clinical.DataQuality
                }
            };
        }
    }
}
```

- [ ] **Step 6: Add `OccurredAt` per trial**

`PayloadBuilder` above stamps every trial with `input.StartedAt`, which is wrong — each trial needs its own timestamp. Add the field to `TrialResult` in `Assets/Scripts/Core/TrialResult.cs`:

```csharp
        /// <summary>When this trial's response window closed. Set by TrialRunner.</summary>
        public DateTime OccurredAt { get; set; }
```

Add `using System;` to the top of that file, then change the `OccurredAt` line in `PayloadBuilder` to:

```csharp
                    OccurredAt = t.OccurredAt == default ? input.StartedAt : t.OccurredAt,
```

- [ ] **Step 7: Run the tests to verify they pass**

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
```

Expected: 94 tests, all PASS.

- [ ] **Step 8: Commit**

```bash
git add Assets/Scripts/Core Assets/Tests/EditMode
git commit -m "feat(core): add query string parsing and telemetry payload builder" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 9: Card assets and catalogue

**Spec:** §10 (asset name mismatch — load the folder, never hardcode), §9.3 (missing sprite fails at boot)

**Files:**
- Create: `Assets/Resources/Cards/*.png` (22 files, copied)
- Create: `Assets/Resources/UI/card_back.png` (copied)
- Create: `Assets/Scripts/Presentation/CardCatalog.cs`
- Create: `Assets/Editor/ImportCardSprites.cs`
- Test: `Assets/Tests/PlayMode/CardCatalogTests.cs`
- Create: `Assets/Tests/PlayMode/OneBack.Runtime.Tests.asmdef`

**Interfaces:**
- Consumes: nothing from Core
- Produces: `sealed class CardCatalog : MonoBehaviour` with `int Count`, `Sprite GetCard(int index)`, `Sprite CardBack`, `string GetName(int index)`, `bool TryValidate(out string error)`

- [ ] **Step 1: Copy the card art into Resources**

The source folder holds 22 major arcana plus a card back. Copy them, keeping the numeric-prefix filenames — `CardCatalog` parses that prefix for ordering, which is why the spec forbids a hardcoded name list.

```bash
cd "D:/Claude/Card game/OneBackTask-Game"
mkdir -p Assets/Resources/Cards Assets/Resources/UI
cp "../Tarot Cats/card_back.png" Assets/Resources/UI/
for f in "../Tarot Cats/"*.png; do
  case "$(basename "$f")" in card_back.png) continue;; esac
  cp "$f" Assets/Resources/Cards/
done
ls Assets/Resources/Cards | wc -l
```

Expected: `22`.

- [ ] **Step 2: Write the sprite import editor script**

Create `Assets/Editor/ImportCardSprites.cs`. Setting import settings by hand for 23 files is error-prone and unrepeatable.

```csharp
using UnityEditor;
using UnityEngine;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Forces every card texture to import as a UI sprite. Run once after copying the art,
    /// and again if the source files are ever replaced.
    /// </summary>
    public static class ImportCardSprites
    {
        [MenuItem("OneBack/Reimport Card Sprites")]
        public static void Reimport()
        {
            int changed = 0;
            foreach (var folder in new[] { "Assets/Resources/Cards", "Assets/Resources/UI" })
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) continue;

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.maxTextureSize = 1024;
                    importer.textureCompression = TextureImporterCompression.Compressed;

                    importer.SaveAndReimport();
                    changed++;
                }
            }

            AssetDatabase.Refresh();
            Debug.Log($"[OneBack] Reimported {changed} card textures as sprites.");
        }
    }
}
```

Run it via the MCP tool `reflection-method-call` targeting `OneBack.EditorTools.ImportCardSprites.Reimport`, or from the Unity menu **OneBack → Reimport Card Sprites**.

- [ ] **Step 3: Create the PlayMode test assembly definition**

Create `Assets/Tests/PlayMode/OneBack.Runtime.Tests.asmdef`:

```json
{
    "name": "OneBack.Runtime.Tests",
    "rootNamespace": "OneBack.Tests",
    "references": [
        "OneBack.Core",
        "OneBack.Runtime",
        "UnityEngine.TestRunner",
        "UnityEditor.TestRunner",
        "Unity.TextMeshPro"
    ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "nunit.framework.dll",
        "Newtonsoft.Json.dll"
    ],
    "autoReferenced": false,
    "defineConstraints": [
        "UNITY_INCLUDE_TESTS"
    ],
    "versionDefines": [],
    "noEngineReferences": false
}
```

- [ ] **Step 4: Write the failing catalogue test**

Create `Assets/Tests/PlayMode/CardCatalogTests.cs`:

```csharp
using NUnit.Framework;
using UnityEngine;
using OneBack.Presentation;

namespace OneBack.Tests
{
    public class CardCatalogTests
    {
        private GameObject _go;
        private CardCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("CardCatalog");
            _catalog = _go.AddComponent<CardCatalog>();
            _catalog.LoadNow();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        [Test]
        public void LoadsTwentyTwoCards()
        {
            Assert.AreEqual(22, _catalog.Count);
        }

        [Test]
        public void LoadsTheCardBack()
        {
            Assert.IsNotNull(_catalog.CardBack);
        }

        [Test]
        public void ValidationPassesWithTheRealAssets()
        {
            Assert.IsTrue(_catalog.TryValidate(out var error), error);
        }

        [Test]
        public void CardsAreOrderedByTheirNumericPrefix()
        {
            Assert.AreEqual("0. The Fool", _catalog.GetName(0));
            Assert.AreEqual("1. The Magician", _catalog.GetName(1));
            Assert.AreEqual("9. The Hermit", _catalog.GetName(9));
            Assert.AreEqual("10. Wheel of Fortune", _catalog.GetName(10));
            Assert.AreEqual("21. The World", _catalog.GetName(21));
        }

        [Test]
        public void EveryIndexReturnsANonNullSprite()
        {
            for (int i = 0; i < _catalog.Count; i++)
                Assert.IsNotNull(_catalog.GetCard(i), $"index {i}");
        }

        [Test]
        public void OutOfRangeIndexThrows()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _catalog.GetCard(-1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _catalog.GetCard(22));
        }
    }
}
```

- [ ] **Step 5: Run the test to verify it fails**

```
tests-run  testMode: "PlayMode"  testAssembly: "OneBack.Runtime.Tests"
```

Expected: compile error — `CardCatalog` does not exist.

- [ ] **Step 6: Write the catalogue**

Create `Assets/Scripts/Presentation/CardCatalog.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// Loads the deck from Resources and exposes it by index.
    ///
    /// Names are read from the files rather than hardcoded. The original prompt doc shipped a
    /// hardcoded list of 21 names that disagreed with the actual 22 files in several places -
    /// see spec section 10. Reading the folder makes that class of bug impossible.
    /// </summary>
    public sealed class CardCatalog : MonoBehaviour
    {
        /// <summary>Major arcana. A different count means the assets are wrong.</summary>
        public const int ExpectedDeckSize = 22;

        private const string CardsPath = "Cards";
        private const string CardBackPath = "UI/card_back";

        private Sprite[] _cards;
        private Sprite _cardBack;

        public int Count => _cards?.Length ?? 0;
        public Sprite CardBack => _cardBack;

        private void Awake() => LoadNow();

        /// <summary>Loads the deck. Called from Awake, and directly by tests.</summary>
        public void LoadNow()
        {
            if (_cards != null) return;

            var loaded = Resources.LoadAll<Sprite>(CardsPath);

            // Order by the numeric prefix in the filename ("10. Wheel of Fortune" -> 10).
            // Alphabetical ordering would put "10." before "2.", silently scrambling the deck.
            _cards = loaded
                .OrderBy(SortKey)
                .ToArray();

            _cardBack = Resources.Load<Sprite>(CardBackPath);
        }

        private static int SortKey(Sprite sprite)
        {
            var name = sprite.name;
            int dot = name.IndexOf('.');
            if (dot > 0 &&
                int.TryParse(name.Substring(0, dot), NumberStyles.Integer,
                             CultureInfo.InvariantCulture, out var n))
            {
                return n;
            }
            return int.MaxValue;   // unparseable names sort last and fail validation
        }

        public Sprite GetCard(int index)
        {
            if (_cards == null) LoadNow();
            if (index < 0 || index >= _cards.Length)
                throw new ArgumentOutOfRangeException(
                    nameof(index), index, $"deck holds {_cards.Length} cards");

            return _cards[index];
        }

        public string GetName(int index) => GetCard(index).name;

        /// <summary>
        /// Boot-time gate. Fails with the offending names listed rather than letting a
        /// missing sprite surface mid-session, where it would corrupt a trial.
        /// See spec section 9.3.
        /// </summary>
        public bool TryValidate(out string error)
        {
            if (_cards == null) LoadNow();

            var problems = new List<string>();

            if (_cards.Length != ExpectedDeckSize)
                problems.Add($"expected {ExpectedDeckSize} cards in Resources/{CardsPath}, found {_cards.Length}");

            if (_cardBack == null)
                problems.Add($"card back missing at Resources/{CardBackPath}");

            for (int i = 0; i < _cards.Length; i++)
            {
                if (_cards[i] == null) { problems.Add($"null sprite at index {i}"); continue; }
                if (SortKey(_cards[i]) == int.MaxValue)
                    problems.Add($"'{_cards[i].name}' has no numeric prefix and cannot be ordered");
            }

            var duplicates = _cards
                .Where(c => c != null)
                .GroupBy(SortKey)
                .Where(g => g.Count() > 1)
                .Select(g => string.Join(", ", g.Select(c => c.name)));

            problems.AddRange(duplicates.Select(d => $"duplicate card number: {d}"));

            error = problems.Count == 0 ? null : string.Join("; ", problems);
            return problems.Count == 0;
        }
    }
}
```

- [ ] **Step 7: Run the tests to verify they pass**

```
tests-run  testMode: "PlayMode"  testAssembly: "OneBack.Runtime.Tests"
```

Expected: 6 tests, all PASS.

If `CardsAreOrderedByTheirNumericPrefix` fails, the copied filenames differ from the source folder — re-run Step 1 and check `ls Assets/Resources/Cards`.

- [ ] **Step 8: Commit**

```bash
git add Assets/Resources Assets/Scripts/Presentation Assets/Editor/ImportCardSprites.cs Assets/Tests/PlayMode
git commit -m "feat(presentation): load the tarot deck from Resources with boot validation" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 10: Thai strings and the Sarabun font asset

**Spec:** §8.6 (typography), §8.7 (draft copy), Global Constraints (no hardcoded UI text)

**Files:**
- Create: `Assets/Fonts/Sarabun-Regular.ttf`, `Assets/Fonts/Sarabun-Bold.ttf`
- Create: `Assets/Resources/Fonts/Sarabun SDF.asset` (generated)
- Create: `Assets/Scripts/Presentation/Strings.cs`
- Test: `Assets/Tests/EditMode/StringsTests.cs` — no, `Strings` lives in the Runtime assembly; test at `Assets/Tests/PlayMode/StringsTests.cs`

**Interfaces:**
- Consumes: `TierConfig`, `TrialOutcome` from Tasks 2 and 5
- Produces: `static class Strings` with `Prompt(int nBack)`, `Yes`, `No`, `Correct`, `Wrong`, `Timeout`, `Counter(int current, int total)`, `ScoreLabel`, `ReadyTitle`, `ReadyButton`, `PracticeBadge`, `SummaryTitle`, `SummaryCorrect(int correct, int total)`, `InstructionsTitle`, `InstructionsBody(int nBack)`, `PracticeCoaching(TrialOutcome outcome, string referenceCard)`, `ErrorMissingPatient`, `FeedbackFor(TrialOutcome outcome)`

- [ ] **Step 1: Import TMP Essential Resources**

TextMeshPro ships inside `com.unity.ugui` in Unity 6, but its runtime assets must be imported once before any TMP component will render. In the Unity Editor: **Window → TextMeshPro → Import TMP Essential Resources**.

Verify it landed:

```bash
ls "D:/Claude/Card game/OneBackTask-Game/Assets/TextMesh Pro/Resources"
```

Expected: a `TMP Settings.asset` and a `Fonts & Materials` folder.

- [ ] **Step 2: Download the Sarabun font**

Sarabun is the Thai government standard UI face — designed for legibility at small sizes, which is exactly what an MCI-facing screen needs. It is licensed under the SIL Open Font License, so it can ship in the build.

```bash
cd "D:/Claude/Card game/OneBackTask-Game"
mkdir -p Assets/Fonts
curl -L -o Assets/Fonts/Sarabun-Regular.ttf \
  "https://github.com/google/fonts/raw/main/ofl/sarabun/Sarabun-Regular.ttf"
curl -L -o Assets/Fonts/Sarabun-Bold.ttf \
  "https://github.com/google/fonts/raw/main/ofl/sarabun/Sarabun-Bold.ttf"
curl -L -o Assets/Fonts/OFL.txt \
  "https://github.com/google/fonts/raw/main/ofl/sarabun/OFL.txt"
ls -la Assets/Fonts
```

Both `.ttf` files must be non-trivial in size (roughly 80-150 KB each). If curl returns an HTML error page instead, fall back to Noto Sans Thai at `https://github.com/google/fonts/raw/main/ofl/notosansthai/NotoSansThai%5Bwdth%2Cwght%5D.ttf` and adjust the filenames below.

- [ ] **Step 3: Generate the TMP font asset**

In the Unity Editor: **Window → TextMeshPro → Font Asset Creator**.

| Setting | Value |
|---|---|
| Source Font File | `Sarabun-Regular` |
| Sampling Point Size | Auto Sizing |
| Padding | 5 |
| Packing Method | Optimum |
| Atlas Resolution | 1024 × 1024 |
| Character Set | Unicode Range (Hex) |
| Character Sequence | `20-7E,E01-E5B,200B,2018-201D,2026` |
| Render Mode | SDFAA |

The range covers Latin/digits (`20-7E`), the complete Thai block (`E01-E5B`), the zero-width space (`200B`) used for manual line breaks, smart quotes, and the ellipsis.

Click **Generate Font Atlas**, then **Save as…** to `Assets/Resources/Fonts/Sarabun SDF.asset`. Saving under `Resources/` lets `Strings` consumers load it without an inspector reference.

- [ ] **Step 4: Write the failing string tests**

Create `Assets/Tests/PlayMode/StringsTests.cs`:

```csharp
using NUnit.Framework;
using OneBack.Core;
using OneBack.Presentation;

namespace OneBack.Tests
{
    public class StringsTests
    {
        [Test]
        public void PromptDiffersBetweenOneBackAndTwoBack()
        {
            Assert.AreNotEqual(Strings.Prompt(1), Strings.Prompt(2));
        }

        [Test]
        public void EveryStringIsNonEmpty()
        {
            Assert.IsNotEmpty(Strings.Prompt(1));
            Assert.IsNotEmpty(Strings.Prompt(2));
            Assert.IsNotEmpty(Strings.Yes);
            Assert.IsNotEmpty(Strings.No);
            Assert.IsNotEmpty(Strings.Correct);
            Assert.IsNotEmpty(Strings.Wrong);
            Assert.IsNotEmpty(Strings.Timeout);
            Assert.IsNotEmpty(Strings.ScoreLabel);
            Assert.IsNotEmpty(Strings.ReadyTitle);
            Assert.IsNotEmpty(Strings.ReadyButton);
            Assert.IsNotEmpty(Strings.PracticeBadge);
            Assert.IsNotEmpty(Strings.SummaryTitle);
            Assert.IsNotEmpty(Strings.InstructionsTitle);
            Assert.IsNotEmpty(Strings.InstructionsBody(1));
            Assert.IsNotEmpty(Strings.InstructionsBody(2));
            Assert.IsNotEmpty(Strings.ErrorMissingPatient);
        }

        [Test]
        public void CounterFormatsCurrentOverTotal()
        {
            StringAssert.Contains("3", Strings.Counter(3, 20));
            StringAssert.Contains("20", Strings.Counter(3, 20));
        }

        [Test]
        public void SummaryCorrectIncludesBothNumbers()
        {
            var s = Strings.SummaryCorrect(17, 20);
            StringAssert.Contains("17", s);
            StringAssert.Contains("20", s);
        }

        [Test]
        public void FeedbackDistinguishesCorrectWrongAndTimeout()
        {
            Assert.AreEqual(Strings.Correct, Strings.FeedbackFor(TrialOutcome.Hit));
            Assert.AreEqual(Strings.Correct, Strings.FeedbackFor(TrialOutcome.CorrectRejection));
            Assert.AreEqual(Strings.Wrong, Strings.FeedbackFor(TrialOutcome.Miss));
            Assert.AreEqual(Strings.Wrong, Strings.FeedbackFor(TrialOutcome.FalseAlarm));
            Assert.AreEqual(Strings.Timeout, Strings.FeedbackFor(TrialOutcome.Omission));
        }

        [Test]
        public void PracticeCoachingNeverMentionsLures()
        {
            // Spec 8.5: a patient who learns what a lure is stops being a valid
            // measurement of one. No coaching string may leak the concept.
            foreach (TrialOutcome outcome in System.Enum.GetValues(typeof(TrialOutcome)))
            {
                var text = Strings.PracticeCoaching(outcome, "9. The Hermit");
                StringAssert.DoesNotContain("lure", text.ToLowerInvariant());
                StringAssert.DoesNotContain("ตัวลวง", text);
            }
        }

        [Test]
        public void AllStringsUseExplicitLineBreaksNotAutoWrap()
        {
            // Thai has no inter-word spaces and TMP cannot segment it, so any string long
            // enough to wrap must carry its own break. See spec 8.6.
            foreach (var s in new[]
            {
                Strings.Prompt(1), Strings.Prompt(2),
                Strings.InstructionsBody(1), Strings.InstructionsBody(2),
                Strings.ErrorMissingPatient
            })
            {
                foreach (var line in s.Split('\n'))
                    Assert.LessOrEqual(line.Length, 42,
                        $"line too long to fit without auto-wrap: '{line}'");
            }
        }
    }
}
```

- [ ] **Step 5: Run the test to verify it fails**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.StringsTests"
```

Expected: compile error — `Strings` does not exist.

- [ ] **Step 6: Write the string table**

Create `Assets/Scripts/Presentation/Strings.cs`:

```csharp
using OneBack.Core;

namespace OneBack.Presentation
{
    /// <summary>
    /// Every patient-facing string. See spec section 8.7.
    ///
    /// Thai has no inter-word spaces and TextMeshPro ships no Thai word segmentation, so
    /// auto-wrap breaks mid-word. Every multi-line string below carries an explicit \n and
    /// is kept short enough to fit - see spec 8.6.
    ///
    /// NOT YET REVIEWED by a native speaker or the clinical lead. See structure.md open item 2.
    /// </summary>
    public static class Strings
    {
        /// <summary>The comparison question. Wording depends on n.</summary>
        public static string Prompt(int nBack) => nBack >= 2
            ? "ไพ่ใบนี้เหมือนกับไพ่เมื่อสองใบก่อนหรือไม่?"
            : "ไพ่ใบนี้เหมือนกับใบก่อนหน้าหรือไม่?";

        public static string Yes => "ใช่";
        public static string No => "ไม่ใช่";

        public static string Correct => "ถูกต้อง!";
        public static string Wrong => "ไม่ถูกต้อง";
        public static string Timeout => "หมดเวลา";

        public static string ScoreLabel => "คะแนน";

        public static string Counter(int current, int total) => $"ข้อ {current} / {total}";

        public static string ReadyTitle => "พร้อมเริ่มหรือยัง?";
        public static string ReadyButton => "เริ่ม";

        public static string PracticeBadge => "แบบฝึกหัด";

        public static string InstructionsTitle => "วิธีเล่น";

        public static string InstructionsBody(int nBack) => nBack >= 2
            ? "ไพ่จะปรากฏทีละใบ\n" +
              "ให้เปรียบเทียบไพ่ใบที่เห็น\n" +
              "กับไพ่เมื่อสองใบก่อนหน้า\n" +
              "ถ้าเหมือนกันให้กด ใช่\n" +
              "ถ้าไม่เหมือนให้กด ไม่ใช่"
            : "ไพ่จะปรากฏทีละใบ\n" +
              "ให้เปรียบเทียบไพ่ใบที่เห็น\n" +
              "กับไพ่ใบก่อนหน้า\n" +
              "ถ้าเหมือนกันให้กด ใช่\n" +
              "ถ้าไม่เหมือนให้กด ไม่ใช่";

        public static string SummaryTitle => "สรุปผล";

        public static string SummaryCorrect(int correct, int total) =>
            $"ตอบถูก {correct} จาก {total} ข้อ";

        public static string SummaryScore(int points) => $"{ScoreLabel} {points}";

        public static string ErrorMissingPatient =>
            "ไม่พบข้อมูลผู้เข้าร่วม\n" +
            "กรุณาติดต่อเจ้าหน้าที่";

        public static string ErrorAssets =>
            "ไม่สามารถโหลดไพ่ได้\n" +
            "กรุณาติดต่อเจ้าหน้าที่";

        /// <summary>Short feedback line shown after every trial.</summary>
        public static string FeedbackFor(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return Correct;
                case TrialOutcome.Omission:
                    return Timeout;
                default:
                    return Wrong;
            }
        }

        /// <summary>
        /// Extra coaching shown only during the practice block.
        ///
        /// Must never mention lures, targets, or any structural property of the sequence -
        /// see spec 8.5. Coaching explains the RULE, never the SCHEDULE.
        /// </summary>
        public static string PracticeCoaching(TrialOutcome outcome, string referenceCardName)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return "ถูกต้องแล้ว ทำต่อได้เลย";
                case TrialOutcome.Omission:
                    return "ลองตอบให้ทันเวลานะ";
                case TrialOutcome.Anticipation:
                    return "ค่อยๆ ดูไพ่ก่อนตอบนะ";
                case TrialOutcome.Invalidated:
                    return "ข้อนี้ข้ามไป";
                default:
                    return "ไพ่ก่อนหน้าคือใบที่ต่างออกไป\nลองดูใหม่อีกครั้ง";
            }
        }

        /// <summary>Symbol shown alongside feedback text, so colour is never the only cue (spec 8.8).</summary>
        public static string IconFor(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return "✓";
                case TrialOutcome.Omission:
                    return "…";
                default:
                    return "✗";
            }
        }
    }
}
```

- [ ] **Step 7: Run the tests to verify they pass**

```
tests-run  testMode: "PlayMode"  testAssembly: "OneBack.Runtime.Tests"
```

Expected: 13 tests, all PASS.

- [ ] **Step 8: Commit**

```bash
git add Assets/Fonts Assets/Resources/Fonts "Assets/TextMesh Pro" Assets/Scripts/Presentation/Strings.cs Assets/Tests/PlayMode/StringsTests.cs
git commit -m "feat(presentation): add Thai string table and Sarabun font asset" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 11: Scene construction

**Spec:** §8.1 (one scene, screens toggled), §8.2 (canvas setup), §8.4 (six screens)

Built by an editor script rather than by hand. A programmatic scene is diffable, repeatable, and reviewable — a hand-built one is none of those.

**Files:**
- Create: `Assets/Scripts/Presentation/ScreenRefs.cs`
- Create: `Assets/Editor/BuildMainGameScene.cs`
- Create: `Assets/Scenes/MainGame.unity` (generated)

**Interfaces:**
- Consumes: `CardCatalog` from Task 9
- Produces: `sealed class ScreenRefs : MonoBehaviour` exposing every scene object later tasks wire to — `GameObject BootScreen, InstructionsScreen, ReadyScreen, TrialScreen, SummaryScreen, ErrorScreen`; `Image CardImage`; `TMP_Text CounterText, ScoreText, FeedbackText, FeedbackIcon, PromptText, PracticeBadge, InstructionsBodyText, ReadyTitleText, SummaryTitleText, SummaryDetailText, ErrorText`; `Button YesButton, NoButton, ReadyButton`; `CanvasGroup ResponsePanel`; `CardCatalog Catalog`

- [ ] **Step 1: Write the screen reference holder**

Create `Assets/Scripts/Presentation/ScreenRefs.cs`. A single wiring surface keeps every other component free of `GameObject.Find`, which silently breaks when a name changes.

```csharp
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// The one place scene objects are wired to code. Every other component takes what it
    /// needs from here rather than searching the hierarchy by name.
    /// </summary>
    public sealed class ScreenRefs : MonoBehaviour
    {
        [Header("Screens")]
        public GameObject BootScreen;
        public GameObject InstructionsScreen;
        public GameObject ReadyScreen;
        public GameObject TrialScreen;
        public GameObject SummaryScreen;
        public GameObject ErrorScreen;

        [Header("Trial screen")]
        public Image CardImage;
        public TMP_Text CounterText;
        public TMP_Text ScoreText;
        public TMP_Text PromptText;
        public TMP_Text FeedbackText;
        public TMP_Text FeedbackIcon;
        public TMP_Text PracticeBadge;
        public CanvasGroup ResponsePanel;
        public Button YesButton;
        public Button NoButton;

        [Header("Instructions / Ready")]
        public TMP_Text InstructionsTitleText;
        public TMP_Text InstructionsBodyText;
        public TMP_Text ReadyTitleText;
        public Button ReadyButton;

        [Header("Summary / Error")]
        public TMP_Text SummaryTitleText;
        public TMP_Text SummaryDetailText;
        public TMP_Text ErrorText;

        [Header("Assets")]
        public CardCatalog Catalog;

        /// <summary>Shows exactly one screen and hides the rest.</summary>
        public void Show(GameObject screen)
        {
            foreach (var s in new[] { BootScreen, InstructionsScreen, ReadyScreen,
                                      TrialScreen, SummaryScreen, ErrorScreen })
            {
                if (s != null) s.SetActive(s == screen);
            }
        }
    }
}
```

- [ ] **Step 2: Write the scene builder**

Create `Assets/Editor/BuildMainGameScene.cs`:

```csharp
using OneBack.Presentation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Builds Assets/Scenes/MainGame.unity from scratch. Rerunnable: it overwrites the scene,
    /// so layout changes are made here and regenerated rather than clicked in the Inspector.
    /// See spec section 8.2 for every constant used below.
    /// </summary>
    public static class BuildMainGameScene
    {
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string FontPath = "Assets/Resources/Fonts/Sarabun SDF.asset";

        // Spec 8.2: reference resolution and match, chosen to behave in both orientations.
        private static readonly Vector2 ReferenceResolution = new Vector2(1200f, 1600f);
        private const float MatchWidthOrHeight = 0.5f;

        private static readonly Color Background = new Color(0.09f, 0.10f, 0.13f);
        private static readonly Color Ink = new Color(0.96f, 0.96f, 0.98f);
        private static readonly Color Muted = new Color(0.62f, 0.65f, 0.72f);
        private static readonly Color Positive = new Color(0.33f, 0.78f, 0.52f);
        private static readonly Color Negative = new Color(0.92f, 0.45f, 0.45f);
        private static readonly Color ButtonFill = new Color(0.18f, 0.21f, 0.28f);

        private static TMP_FontAsset _font;

        [MenuItem("OneBack/Build MainGame Scene")]
        public static void Build()
        {
            _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (_font == null)
                Debug.LogWarning($"[OneBack] Font asset not found at {FontPath}. " +
                                 "Text will fall back to the TMP default and Thai will not render. " +
                                 "Complete Task 10 step 3 first.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildCamera();
            var canvas = BuildCanvas();
            var refs = canvas.gameObject.AddComponent<ScreenRefs>();

            var catalogGo = new GameObject("CardCatalog");
            refs.Catalog = catalogGo.AddComponent<CardCatalog>();

            refs.BootScreen = BuildBootScreen(canvas.transform, refs);
            refs.InstructionsScreen = BuildInstructionsScreen(canvas.transform, refs);
            refs.ReadyScreen = BuildReadyScreen(canvas.transform, refs);
            refs.TrialScreen = BuildTrialScreen(canvas.transform, refs);
            refs.SummaryScreen = BuildSummaryScreen(canvas.transform, refs);
            refs.ErrorScreen = BuildErrorScreen(canvas.transform, refs);

            refs.Show(refs.BootScreen);

            System.IO.Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            RegisterInBuildSettings();
            AssetDatabase.Refresh();

            Debug.Log($"[OneBack] Built {ScenePath}");
        }

        /// <summary>
        /// Registers the scene as build scene 0. Done here rather than by hand because the
        /// PlayMode tests load it through SceneManager by name - which only resolves for
        /// scenes present in Build Settings.
        /// </summary>
        private static void RegisterInBuildSettings()
        {
            var existing = EditorBuildSettings.scenes;
            if (existing.Length == 1 && existing[0].path == ScenePath) return;

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("[OneBack] Registered MainGame.unity as build scene 0.");
        }

        private static void BuildCamera()
        {
            var go = new GameObject("Main Camera");
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.orthographic = true;
            go.tag = "MainCamera";
        }

        private static Canvas BuildCanvas()
        {
            var go = new GameObject("Canvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = MatchWidthOrHeight;

            new GameObject("EventSystem",
                typeof(UnityEngine.EventSystems.EventSystem),
                typeof(UnityEngine.EventSystems.StandaloneInputModule));

            return canvas;
        }

        // ---- screen builders -------------------------------------------------

        private static GameObject BuildBootScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("BootScreen", parent);
            Label("Loading", screen.transform, "...", 48, Muted,
                  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(800, 120));
            return screen;
        }

        private static GameObject BuildInstructionsScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("InstructionsScreen", parent);

            refs.InstructionsTitleText = Label("Title", screen.transform, "", 64, Ink,
                new Vector2(0.5f, 0.88f), new Vector2(0.5f, 0.88f), new Vector2(1000, 100));

            refs.InstructionsBodyText = Label("Body", screen.transform, "", 44, Ink,
                new Vector2(0.5f, 0.52f), new Vector2(0.5f, 0.52f), new Vector2(1000, 500));

            return screen;
        }

        private static GameObject BuildReadyScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("ReadyScreen", parent);

            refs.ReadyTitleText = Label("Title", screen.transform, "", 60, Ink,
                new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f), new Vector2(1000, 140));

            refs.ReadyButton = BigButton("StartButton", screen.transform, "", 52,
                new Vector2(0.5f, 0.35f), new Vector2(520, 150));

            return screen;
        }

        private static GameObject BuildTrialScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("TrialScreen", parent);

            refs.CounterText = Label("Counter", screen.transform, "", 40, Muted,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(360, 80));
            Anchor(refs.CounterText.rectTransform, new Vector2(40, -60), TextAlignmentOptions.Left);

            refs.ScoreText = Label("Score", screen.transform, "", 40, Muted,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(360, 80));
            Anchor(refs.ScoreText.rectTransform, new Vector2(-40, -60), TextAlignmentOptions.Right);

            refs.PracticeBadge = Label("PracticeBadge", screen.transform, "", 36, Positive,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(500, 70));
            Anchor(refs.PracticeBadge.rectTransform, new Vector2(0, -60), TextAlignmentOptions.Center);

            // Card: 45% of the shorter screen axis, aspect preserved (spec 8.2).
            var cardGo = new GameObject("CardImage", typeof(RectTransform), typeof(Image),
                                        typeof(AspectRatioFitter));
            cardGo.transform.SetParent(screen.transform, false);
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.62f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(540, 810);
            var fitter = cardGo.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 2f / 3f;
            refs.CardImage = cardGo.GetComponent<Image>();
            refs.CardImage.preserveAspect = true;

            refs.PromptText = Label("Prompt", screen.transform, "", 44, Ink,
                new Vector2(0.5f, 0.30f), new Vector2(0.5f, 0.30f), new Vector2(1100, 120));

            refs.FeedbackIcon = Label("FeedbackIcon", screen.transform, "", 96, Ink,
                new Vector2(0.5f, 0.46f), new Vector2(0.5f, 0.46f), new Vector2(200, 140));

            refs.FeedbackText = Label("FeedbackText", screen.transform, "", 46, Ink,
                new Vector2(0.5f, 0.36f), new Vector2(0.5f, 0.36f), new Vector2(1100, 160));

            // Response panel: two buttons, each >= 25% width and >= 120px tall (spec 8.2).
            var panelGo = new GameObject("ResponsePanel", typeof(RectTransform), typeof(CanvasGroup));
            panelGo.transform.SetParent(screen.transform, false);
            var panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0f, 0f);
            panelRt.anchorMax = new Vector2(1f, 0.22f);
            panelRt.offsetMin = new Vector2(60, 60);
            panelRt.offsetMax = new Vector2(-60, 0);
            refs.ResponsePanel = panelGo.GetComponent<CanvasGroup>();

            refs.YesButton = BigButton("YesButton", panelGo.transform, "", 52,
                new Vector2(0.25f, 0.5f), new Vector2(440, 170));
            refs.NoButton = BigButton("NoButton", panelGo.transform, "", 52,
                new Vector2(0.75f, 0.5f), new Vector2(440, 170));

            return screen;
        }

        private static GameObject BuildSummaryScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("SummaryScreen", parent);

            refs.SummaryTitleText = Label("Title", screen.transform, "", 64, Ink,
                new Vector2(0.5f, 0.72f), new Vector2(0.5f, 0.72f), new Vector2(1000, 120));

            refs.SummaryDetailText = Label("Detail", screen.transform, "", 48, Ink,
                new Vector2(0.5f, 0.48f), new Vector2(0.5f, 0.48f), new Vector2(1000, 320));

            return screen;
        }

        private static GameObject BuildErrorScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("ErrorScreen", parent);

            refs.ErrorText = Label("ErrorText", screen.transform, "", 46, Negative,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1000, 400));

            return screen;
        }

        // ---- primitives ------------------------------------------------------

        private static GameObject Panel(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private static TMP_Text Label(string name, Transform parent, string text, float size,
                                      Color color, Vector2 anchorMin, Vector2 anchorMax,
                                      Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = Vector2.zero;

            var t = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;   // Thai: breaks are explicit (spec 8.6)
            t.lineSpacing = 25f;            // raised for stacked tone marks (spec 8.6)
            t.overflowMode = TextOverflowModes.Overflow;

            return t;
        }

        private static void Anchor(RectTransform rt, Vector2 offset, TextAlignmentOptions align)
        {
            rt.anchoredPosition = offset;
            rt.pivot = new Vector2(
                Mathf.Approximately(rt.anchorMin.x, 0f) ? 0f :
                Mathf.Approximately(rt.anchorMin.x, 1f) ? 1f : 0.5f,
                Mathf.Approximately(rt.anchorMin.y, 1f) ? 1f : 0.5f);

            var text = rt.GetComponent<TMP_Text>();
            if (text != null) text.alignment = align;
        }

        private static Button BigButton(string name, Transform parent, string label, float size,
                                        Vector2 anchor, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = Vector2.zero;

            var image = go.GetComponent<Image>();
            image.color = ButtonFill;

            var text = Label("Label", go.transform, label, size, Ink,
                             new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), sizeDelta);
            text.rectTransform.anchoredPosition = Vector2.zero;

            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(0.26f, 0.30f, 0.40f);
            colors.pressedColor = new Color(0.32f, 0.38f, 0.50f);
            colors.fadeDuration = 0.05f;   // near-instant, so RT is not confounded by animation
            button.colors = colors;

            return button;
        }
    }
}
```

- [ ] **Step 3: Build the scene**

Run **OneBack → Build MainGame Scene** from the Unity menu, or via the MCP tool `reflection-method-call` on `OneBack.EditorTools.BuildMainGameScene.Build`.

- [ ] **Step 4: Verify the scene visually**

```
scene-open  path: "Assets/Scenes/MainGame.unity"
```

Then activate the trial screen and capture it:

```
gameobject-find      path: "Canvas/TrialScreen"
gameobject-modify    set activeSelf: true   (and set BootScreen activeSelf: false)
screenshot-game-view
```

Expected: a dark screen with a card placeholder centred, a counter top-left, a score top-right, and two large buttons across the bottom. Text will be blank — `Strings` is not wired until Task 13. Confirm the two buttons are each at least a quarter of the screen width.

- [ ] **Step 5: Commit**

```bash
git add Assets/Scenes/MainGame.unity Assets/Editor/BuildMainGameScene.cs Assets/Scripts/Presentation/ScreenRefs.cs
git commit -m "feat(presentation): build MainGame scene programmatically" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 12: Card view and trial runner

**Spec:** §6.1 (the blank gap), §6.4 (timing), §6.5 (reaction time), §8.3 (card back fills blanks)

This is where the test's validity actually lives. If the blank gap is wrong, every number the rest of the system computes is measuring the wrong thing.

**Files:**
- Create: `Assets/Scripts/Presentation/CardView.cs`
- Create: `Assets/Scripts/Session/TrialRunner.cs`
- Test: `Assets/Tests/PlayMode/TrialRunnerTests.cs`

**Interfaces:**
- Consumes: `ScreenRefs`, `CardCatalog`, `Strings` (Tasks 9-11); `TrialPlan`, `TrialResult`, `TierConfig`, `Answer` (Tasks 2, 5)
- Produces:
  - `sealed class CardView : MonoBehaviour` with `void Bind(Image image, CardCatalog catalog)`, `void ShowCard(int index)`, `void ShowBack()`, `int? CurrentCardIndex`, `bool IsShowingBack`
  - `sealed class TrialRunner : MonoBehaviour` with `void Bind(ScreenRefs refs, TierConfig cfg, CardView cardView)`, `IEnumerator Run(TrialPlan plan, Action<TrialResult> onComplete)`, `void SubmitAnswer(Answer answer)`, `void InvalidateCurrentTrial()`, `bool IsAwaitingResponse`

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/PlayMode/TrialRunnerTests.cs`. These run in PlayMode because they need real coroutine time.

```csharp
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;
using UnityEngine;
using UnityEngine.TestTools;

namespace OneBack.Tests
{
    public class TrialRunnerTests
    {
        private GameObject _root;
        private ScreenRefs _refs;
        private TrialRunner _runner;
        private CardView _cardView;
        private CardCatalog _catalog;

        /// <summary>Builds a minimal in-memory rig - no scene file needed.</summary>
        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("TestRig");

            _catalog = _root.AddComponent<CardCatalog>();
            _catalog.LoadNow();

            var canvasGo = new GameObject("Canvas", typeof(Canvas));
            canvasGo.transform.SetParent(_root.transform, false);

            var imageGo = new GameObject("Card", typeof(UnityEngine.UI.Image));
            imageGo.transform.SetParent(canvasGo.transform, false);

            var panelGo = new GameObject("Panel", typeof(CanvasGroup));
            panelGo.transform.SetParent(canvasGo.transform, false);

            _refs = _root.AddComponent<ScreenRefs>();
            _refs.CardImage = imageGo.GetComponent<UnityEngine.UI.Image>();
            _refs.ResponsePanel = panelGo.GetComponent<CanvasGroup>();
            _refs.Catalog = _catalog;

            _cardView = _root.AddComponent<CardView>();
            _cardView.Bind(_refs.CardImage, _catalog);

            _runner = _root.AddComponent<TrialRunner>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private static TrialPlan Plan(bool isTarget) =>
            new TrialPlan(1, false, isTarget, false, referenceCardIndex: 4,
                          probeCardIndex: isTarget ? 4 : 11);

        /// <summary>Short timings so the tests finish quickly; ratios still hold.</summary>
        private TierConfig FastTier(int tier)
        {
            var cfg = TierConfig.ForTier(tier);
            _runner.Bind(_refs, cfg, _cardView);
            return cfg;
        }

        [UnityTest]
        public IEnumerator TierOne_ShowsReferenceThenBackThenProbe()
        {
            var cfg = FastTier(1);
            _runner.Bind(_refs, cfg, _cardView);
            _runner.TimeScaleForTests = 0.05f;   // 20x faster

            var observed = new List<string>();
            _runner.OnPhaseChangedForTests = phase => observed.Add(phase);

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            // Answer as soon as the prompt opens.
            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);

            while (result == null) yield return null;

            // The blank between reference and probe is what stops a match trial from
            // being answerable off a visual non-event. See spec 6.1.
            CollectionAssert.AreEqual(
                new[] { "reference", "blank", "probe", "prompt", "feedback" }, observed);
        }

        [UnityTest]
        public IEnumerator TierTwo_ShowsProbeOnlyWithNoReferencePhase()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.05f;

            var observed = new List<string>();
            _runner.OnPhaseChangedForTests = phase => observed.Add(phase);

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            CollectionAssert.DoesNotContain(observed, "reference");
            CollectionAssert.AreEqual(new[] { "probe", "prompt", "feedback" }, observed);
        }

        [UnityTest]
        public IEnumerator DuringTheBlankPhaseTheCardBackIsShown()
        {
            var cfg = FastTier(1);
            _runner.TimeScaleForTests = 0.2f;

            bool sawBackDuringBlank = false;
            _runner.OnPhaseChangedForTests = phase =>
            {
                if (phase == "blank") sawBackDuringBlank = _cardView.IsShowingBack;
            };

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.IsTrue(sawBackDuringBlank, "blank phase must show the card back, not an empty rect");
        }

        [UnityTest]
        public IEnumerator ProbePhaseShowsTheProbeCard()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.2f;

            int? probeShown = null;
            _runner.OnPhaseChangedForTests = phase =>
            {
                if (phase == "probe") probeShown = _cardView.CurrentCardIndex;
            };

            var plan = Plan(false);
            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(plan, r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.AreEqual(plan.ProbeCardIndex, probeShown);
        }

        [UnityTest]
        public IEnumerator NoResponseWithinTheWindowProducesAnOmission()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.02f;   // 5000ms timeout -> 100ms

            TrialResult result = null;
            yield return _runner.Run(Plan(true), r => result = r);

            Assert.IsNotNull(result);
            Assert.AreEqual(TrialOutcome.Omission, result.Outcome);
            Assert.AreEqual(Answer.None, result.Answer);
            Assert.AreEqual(-1, result.ResponseTimeMs);
        }

        [UnityTest]
        public IEnumerator AnsweringProducesAPositiveReactionTime()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            yield return new WaitForSeconds(0.05f);
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.Greater(result.ResponseTimeMs, 0);
            Assert.AreEqual(TrialOutcome.Hit, result.Outcome);
        }

        [UnityTest]
        public IEnumerator AnswersAreIgnoredBeforeThePromptOpens()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            // Tap during the probe phase - must not register.
            _runner.SubmitAnswer(Answer.Yes);
            Assert.IsFalse(_runner.IsAwaitingResponse);

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.AreEqual(Answer.No, result.Answer, "the pre-prompt tap must have been discarded");
        }

        [UnityTest]
        public IEnumerator InvalidatingMidTrialEndsItAsInvalidated()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(true), r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.InvalidateCurrentTrial();
            while (result == null) yield return null;

            Assert.AreEqual(TrialOutcome.Invalidated, result.Outcome);
        }

        [UnityTest]
        public IEnumerator ResponsePanelIsInteractableOnlyDuringThePrompt()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.1f;

            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(Plan(false), r => result = r));

            Assert.IsFalse(_refs.ResponsePanel.interactable, "panel must start closed");

            while (!_runner.IsAwaitingResponse) yield return null;
            Assert.IsTrue(_refs.ResponsePanel.interactable);

            _runner.SubmitAnswer(Answer.No);
            while (result == null) yield return null;

            Assert.IsFalse(_refs.ResponsePanel.interactable, "panel must close after answering");
        }

        [UnityTest]
        public IEnumerator ResultCarriesTheOriginatingPlanAndATimestamp()
        {
            var cfg = FastTier(2);
            _runner.TimeScaleForTests = 0.05f;

            var plan = Plan(true);
            TrialResult result = null;
            _runner.StartCoroutine(_runner.Run(plan, r => result = r));

            while (!_runner.IsAwaitingResponse) yield return null;
            _runner.SubmitAnswer(Answer.Yes);
            while (result == null) yield return null;

            Assert.AreSame(plan, result.Plan);
            Assert.AreNotEqual(default(System.DateTime), result.OccurredAt);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.TrialRunnerTests"
```

Expected: compile error — `CardView` and `TrialRunner` do not exist.

- [ ] **Step 3: Write the card view**

Create `Assets/Scripts/Presentation/CardView.cs`:

```csharp
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// Puts a single card on screen. Blank phases show the card back rather than an empty
    /// rect, so the layout never jumps and the transition into a match trial looks exactly
    /// like the transition into a non-match one. See spec 8.3.
    /// </summary>
    public sealed class CardView : MonoBehaviour
    {
        private Image _image;
        private CardCatalog _catalog;

        /// <summary>The deck index currently displayed, or null when showing the back.</summary>
        public int? CurrentCardIndex { get; private set; }

        public bool IsShowingBack => CurrentCardIndex == null;

        public void Bind(Image image, CardCatalog catalog)
        {
            _image = image;
            _catalog = catalog;
            ShowBack();
        }

        public void ShowCard(int index)
        {
            CurrentCardIndex = index;
            if (_image != null && _catalog != null)
            {
                _image.sprite = _catalog.GetCard(index);
                _image.enabled = true;
            }
        }

        public void ShowBack()
        {
            CurrentCardIndex = null;
            if (_image != null && _catalog != null)
            {
                _image.sprite = _catalog.CardBack;
                _image.enabled = true;
            }
        }
    }
}
```

- [ ] **Step 4: Write the trial runner**

Create `Assets/Scripts/Session/TrialRunner.cs`:

```csharp
using System;
using System.Collections;
using System.Diagnostics;
using OneBack.Core;
using OneBack.Presentation;
using UnityEngine;

namespace OneBack.Session
{
    /// <summary>
    /// Runs one trial: present, prompt, capture, feedback. See spec sections 6.1 and 6.4.
    ///
    /// Reaction time uses Stopwatch, started on the frame the prompt actually paints -
    /// not when the logic fires. Time.time is frame-quantised and pauses with timescale,
    /// which would silently corrupt every RT in the session.
    /// </summary>
    public sealed class TrialRunner : MonoBehaviour
    {
        private ScreenRefs _refs;
        private TierConfig _cfg;
        private CardView _cardView;

        private readonly Stopwatch _rtClock = new Stopwatch();
        private Answer _submitted = Answer.None;
        private bool _invalidated;

        /// <summary>True only while the prompt is open and a tap would count.</summary>
        public bool IsAwaitingResponse { get; private set; }

        /// <summary>Test hook: scales every phase duration. 1.0 in production.</summary>
        public float TimeScaleForTests { get; set; } = 1f;

        /// <summary>Test hook: fires as each phase begins. Null in production.</summary>
        public Action<string> OnPhaseChangedForTests { get; set; }

        public void Bind(ScreenRefs refs, TierConfig cfg, CardView cardView)
        {
            _refs = refs;
            _cfg = cfg;
            _cardView = cardView;
        }

        public IEnumerator Run(TrialPlan plan, Action<TrialResult> onComplete)
        {
            _submitted = Answer.None;
            _invalidated = false;
            IsAwaitingResponse = false;
            ClosePrompt();
            SetFeedback(null, null);

            if (_cfg.Presentation == PresentationMode.ReshowReference)
            {
                EnterPhase("reference");
                _cardView.ShowCard(plan.ReferenceCardIndex);
                yield return Wait(_cfg.ReferenceMs);

                // The blank is load-bearing, not polish. Without it a match trial shows the
                // same sprite twice in a row and the screen never changes, letting the
                // patient answer YES off a visual non-event. See spec 6.1.
                EnterPhase("blank");
                _cardView.ShowBack();
                yield return Wait(_cfg.BlankMs);
            }

            EnterPhase("probe");
            _cardView.ShowCard(plan.ProbeCardIndex);
            yield return Wait(_cfg.ProbeMs);

            EnterPhase("prompt");
            _cardView.ShowBack();
            OpenPrompt(plan);

            // Start the clock only after the prompt has been rendered for one frame.
            yield return new WaitForEndOfFrame();
            _rtClock.Restart();
            IsAwaitingResponse = true;

            double timeoutMs = _cfg.ResponseTimeoutMs * TimeScaleForTests;
            while (IsAwaitingResponse &&
                   _submitted == Answer.None &&
                   !_invalidated &&
                   _rtClock.Elapsed.TotalMilliseconds < timeoutMs)
            {
                yield return null;
            }

            int rtMs = _submitted == Answer.None
                ? -1
                : (int)Math.Round(_rtClock.Elapsed.TotalMilliseconds / TimeScaleForTests);

            _rtClock.Stop();
            IsAwaitingResponse = false;
            ClosePrompt();

            var result = new TrialResult(plan, _submitted, rtMs, _invalidated, _cfg.AnticipationMs)
            {
                OccurredAt = DateTime.UtcNow
            };

            EnterPhase("feedback");
            SetFeedback(Strings.FeedbackFor(result.Outcome), Strings.IconFor(result.Outcome));
            yield return Wait(_cfg.FeedbackMs);

            SetFeedback(null, null);
            _cardView.ShowBack();
            yield return Wait(_cfg.InterTrialMs);

            onComplete?.Invoke(result);
        }

        /// <summary>Called by the YES/NO buttons. Ignored unless the prompt is open.</summary>
        public void SubmitAnswer(Answer answer)
        {
            if (!IsAwaitingResponse) return;
            if (_submitted != Answer.None) return;
            _submitted = answer;
        }

        /// <summary>
        /// The tab lost visibility: the patient never saw this trial. Ends it immediately
        /// as Invalidated rather than letting it time out into a Miss they had no chance at.
        /// See spec 9.3.
        /// </summary>
        public void InvalidateCurrentTrial() => _invalidated = true;

        private IEnumerator Wait(int milliseconds)
        {
            float seconds = milliseconds / 1000f * TimeScaleForTests;
            if (seconds <= 0f) yield break;
            yield return new WaitForSecondsRealtime(seconds);
        }

        private void EnterPhase(string phase) => OnPhaseChangedForTests?.Invoke(phase);

        private void OpenPrompt(TrialPlan plan)
        {
            if (_refs == null) return;

            if (_refs.PromptText != null) _refs.PromptText.text = Strings.Prompt(_cfg.NBack);

            if (_refs.ResponsePanel != null)
            {
                _refs.ResponsePanel.alpha = 1f;
                _refs.ResponsePanel.interactable = true;
                _refs.ResponsePanel.blocksRaycasts = true;
            }
        }

        private void ClosePrompt()
        {
            if (_refs == null) return;

            if (_refs.PromptText != null) _refs.PromptText.text = string.Empty;

            if (_refs.ResponsePanel != null)
            {
                _refs.ResponsePanel.alpha = 0f;
                _refs.ResponsePanel.interactable = false;
                _refs.ResponsePanel.blocksRaycasts = false;
            }
        }

        private void SetFeedback(string text, string icon)
        {
            if (_refs == null) return;
            if (_refs.FeedbackText != null) _refs.FeedbackText.text = text ?? string.Empty;
            if (_refs.FeedbackIcon != null) _refs.FeedbackIcon.text = icon ?? string.Empty;
        }
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.TrialRunnerTests"
```

Expected: 10 tests, all PASS.

`TierOne_ShowsReferenceThenBackThenProbe` and `DuringTheBlankPhaseTheCardBackIsShown` are the two that matter most — they are the executable statement of spec §6.1, and if either regresses the whole instrument silently stops measuring memory.

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Presentation/CardView.cs Assets/Scripts/Session/TrialRunner.cs Assets/Tests/PlayMode/TrialRunnerTests.cs
git commit -m "feat(session): add trial runner with load-bearing blank gap and stopwatch RT" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 13: Session context and the browser bridge

**Spec:** §5 (context injected at startup, never baked), §9.3 (missing patient_id fails at boot)

**Files:**
- Create: `Assets/Plugins/WebGL/OneBackBridge.jslib`
- Create: `Assets/Scripts/Platform/WebBridge.cs`
- Create: `Assets/Scripts/Session/SessionContext.cs`
- Test: `Assets/Tests/PlayMode/SessionContextTests.cs`

**Interfaces:**
- Consumes: `QueryStringParser`, `TierConfig` from Tasks 2 and 8
- Produces:
  - `static class WebBridge` with `string GetQueryString()`, `void SendBeacon(string url, string json)`, `string EditorQueryOverride` (settable)
  - `sealed class SessionContext` with `string PatientId, SessionId, Lang`, `int RequestedTier`, `bool TierDefaulted`, `TierConfig Config`, `int Seed`, `bool IsValid`, `string ValidationError`, and `static SessionContext FromQueryString(string query, Func<int> seedSource = null)`

- [ ] **Step 1: Write the failing tests**

Create `Assets/Tests/PlayMode/SessionContextTests.cs`:

```csharp
using NUnit.Framework;
using OneBack.Core;
using OneBack.Session;

namespace OneBack.Tests
{
    public class SessionContextTests
    {
        [Test]
        public void ValidQueryProducesAUsableContext()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=b2d4f6a8&tier=2");

            Assert.IsTrue(ctx.IsValid, ctx.ValidationError);
            Assert.AreEqual("b2d4f6a8", ctx.PatientId);
            Assert.AreEqual(2, ctx.RequestedTier);
            Assert.AreEqual(2, ctx.Config.Tier);
            Assert.IsFalse(ctx.TierDefaulted);
        }

        [Test]
        public void MissingPatientIdIsInvalid()
        {
            var ctx = SessionContext.FromQueryString("?tier=2");
            Assert.IsFalse(ctx.IsValid);
            Assert.IsNotEmpty(ctx.ValidationError);
        }

        [Test]
        public void BlankPatientIdIsInvalid()
        {
            Assert.IsFalse(SessionContext.FromQueryString("?patient_id=&tier=2").IsValid);
            Assert.IsFalse(SessionContext.FromQueryString("?patient_id=%20%20").IsValid);
        }

        [Test]
        public void EmptyQueryIsInvalid()
        {
            Assert.IsFalse(SessionContext.FromQueryString("").IsValid);
            Assert.IsFalse(SessionContext.FromQueryString(null).IsValid);
        }

        [Test]
        public void MissingTierDefaultsToTierOneAndFlagsIt()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=abc");
            Assert.IsTrue(ctx.IsValid, "a missing tier must not block the session");
            Assert.AreEqual(1, ctx.Config.Tier);
            Assert.IsTrue(ctx.TierDefaulted);
        }

        [Test]
        public void UnparseableOrOutOfRangeTierDefaultsAndFlags()
        {
            foreach (var q in new[] { "?patient_id=a&tier=abc", "?patient_id=a&tier=0",
                                      "?patient_id=a&tier=9", "?patient_id=a&tier=-2" })
            {
                var ctx = SessionContext.FromQueryString(q);
                Assert.IsTrue(ctx.IsValid, q);
                Assert.AreEqual(1, ctx.Config.Tier, q);
                Assert.IsTrue(ctx.TierDefaulted, q);
            }
        }

        [Test]
        public void EachContextGetsAFreshSessionId()
        {
            var a = SessionContext.FromQueryString("?patient_id=abc&tier=1");
            var b = SessionContext.FromQueryString("?patient_id=abc&tier=1");
            Assert.IsNotEmpty(a.SessionId);
            Assert.AreNotEqual(a.SessionId, b.SessionId);
        }

        [Test]
        public void SeedIsRecordedSoTheSessionCanBeReplayed()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=abc&tier=3", () => 12345);
            Assert.AreEqual(12345, ctx.Seed);
        }

        [Test]
        public void LangIsCarriedButDefaultsToThai()
        {
            Assert.AreEqual("th", SessionContext.FromQueryString("?patient_id=a").Lang);
            Assert.AreEqual("en", SessionContext.FromQueryString("?patient_id=a&lang=en").Lang);
        }
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.SessionContextTests"
```

Expected: compile error — `SessionContext` does not exist.

- [ ] **Step 3: Write the jslib bridge**

Create `Assets/Plugins/WebGL/OneBackBridge.jslib`:

```javascript
mergeInto(LibraryManager.library, {

  // Returns the page's query string, including the leading '?'.
  OneBackGetQueryString: function () {
    var s = "";
    try { s = window.location.search || ""; } catch (e) { s = ""; }
    var size = lengthBytesUTF8(s) + 1;
    var buffer = _malloc(size);
    stringToUTF8(s, buffer, size);
    return buffer;
  },

  // Best-effort delivery during page unload. sendBeacon is the only API the browser
  // guarantees will still run once the tab is closing.
  OneBackSendBeacon: function (urlPtr, jsonPtr) {
    try {
      var url = UTF8ToString(urlPtr);
      var body = UTF8ToString(jsonPtr);
      if (navigator && navigator.sendBeacon) {
        navigator.sendBeacon(url, new Blob([body], { type: 'application/json' }));
      }
    } catch (e) {
      // Unload path: nothing useful can be done with an error here.
    }
  },

  // Registers a page-visibility listener that calls back into Unity.
  // objectName must be a GameObject present in the scene.
  OneBackRegisterVisibility: function (objectNamePtr, methodNamePtr) {
    try {
      var objectName = UTF8ToString(objectNamePtr);
      var methodName = UTF8ToString(methodNamePtr);
      document.addEventListener('visibilitychange', function () {
        if (typeof unityInstance !== 'undefined' && unityInstance) {
          unityInstance.SendMessage(objectName, methodName,
            document.hidden ? "hidden" : "visible");
        }
      });
    } catch (e) { }
  }

});
```

- [ ] **Step 4: Write the C# wrapper**

Create `Assets/Scripts/Platform/WebBridge.cs`:

```csharp
using System.Runtime.InteropServices;
using UnityEngine;

namespace OneBack.Platform
{
    /// <summary>
    /// The only place that talks to the browser. Everything is guarded so the game still
    /// runs in the Editor, where none of these functions exist.
    /// </summary>
    public static class WebBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern System.IntPtr OneBackGetQueryString();
        [DllImport("__Internal")] private static extern void OneBackSendBeacon(string url, string json);
        [DllImport("__Internal")] private static extern void OneBackRegisterVisibility(string objectName, string methodName);
#endif

        /// <summary>
        /// Editor-only stand-in for the URL. Set this to exercise different patients and
        /// tiers without building. Ignored in a real WebGL build.
        /// </summary>
        public static string EditorQueryOverride { get; set; } =
            "?patient_id=editor-test-patient&tier=2&lang=th";

        public static string GetQueryString()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var ptr = OneBackGetQueryString();
            return Marshal.PtrToStringAuto(ptr);
#else
            return EditorQueryOverride;
#endif
        }

        public static void SendBeacon(string url, string json)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackSendBeacon(url, json);
#else
            Debug.Log($"[OneBack] SendBeacon (editor no-op) -> {url} ({json?.Length ?? 0} bytes)");
#endif
        }

        /// <summary>
        /// Asks the browser to notify <paramref name="objectName"/> when the tab is hidden
        /// or shown. The receiving method must take a single string ("hidden" / "visible").
        /// </summary>
        public static void RegisterVisibilityCallback(string objectName, string methodName)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            OneBackRegisterVisibility(objectName, methodName);
#endif
        }
    }
}
```

- [ ] **Step 5: Write the session context**

Create `Assets/Scripts/Session/SessionContext.cs`:

```csharp
using System;
using OneBack.Core;

namespace OneBack.Session
{
    /// <summary>
    /// Who is playing, at what difficulty, with which seed. Injected at startup from the
    /// URL - never compiled into the build, which would mean one build per patient.
    /// See spec section 5.
    /// </summary>
    public sealed class SessionContext
    {
        public string PatientId { get; private set; }
        public string SessionId { get; private set; }
        public string Lang { get; private set; }

        /// <summary>What the URL asked for, before validation.</summary>
        public int RequestedTier { get; private set; }

        /// <summary>True when the requested tier was unusable and tier 1 was substituted.</summary>
        public bool TierDefaulted { get; private set; }

        public TierConfig Config { get; private set; }

        /// <summary>Logged in telemetry so any session can be replayed exactly.</summary>
        public int Seed { get; private set; }

        public bool IsValid => string.IsNullOrEmpty(ValidationError);
        public string ValidationError { get; private set; }

        private SessionContext() { }

        public static SessionContext FromQueryString(string query, Func<int> seedSource = null)
        {
            var q = QueryStringParser.Parse(query);

            var ctx = new SessionContext
            {
                SessionId = Guid.NewGuid().ToString(),
                Lang = QueryStringParser.GetOrNull(q, "lang") ?? "th",
                Seed = (seedSource ?? DefaultSeed)()
            };

            // A session without a patient is unusable data. Refuse rather than collect an
            // orphan record the platform can never attach to anyone. See spec 9.3.
            ctx.PatientId = QueryStringParser.GetOrNull(q, "patient_id");
            if (string.IsNullOrWhiteSpace(ctx.PatientId))
            {
                ctx.ValidationError = "patient_id is missing from the URL";
                ctx.Config = TierConfig.ForTier(1);
                return ctx;
            }

            ctx.PatientId = ctx.PatientId.Trim();

            // A bad tier, by contrast, must NOT stop the patient playing - fall back and flag it.
            var tierText = QueryStringParser.GetOrNull(q, "tier");
            if (!int.TryParse(tierText, out var tier) || !TierConfig.IsKnownTier(tier))
            {
                ctx.RequestedTier = 1;
                ctx.TierDefaulted = true;
            }
            else
            {
                ctx.RequestedTier = tier;
                ctx.TierDefaulted = false;
            }

            ctx.Config = TierConfig.ForTier(ctx.RequestedTier);
            return ctx;
        }

        private static int DefaultSeed() =>
            unchecked((int)(DateTime.UtcNow.Ticks & 0x7FFFFFFF));
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.SessionContextTests"
```

Expected: 9 tests, all PASS.

- [ ] **Step 7: Commit**

```bash
git add Assets/Plugins/WebGL Assets/Scripts/Platform Assets/Scripts/Session/SessionContext.cs Assets/Tests/PlayMode/SessionContextTests.cs
git commit -m "feat(platform): inject patient context from the browser URL" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 14: Telemetry sinks, retry and the offline queue

**Spec:** §9.1 (payload adapted at the edge), §9.2 (send policy)

**Files:**
- Create: `Assets/Scripts/Telemetry/ITelemetrySink.cs`
- Create: `Assets/Scripts/Telemetry/StubSink.cs`
- Create: `Assets/Scripts/Telemetry/OfflineQueue.cs`
- Create: `Assets/Scripts/Telemetry/UnityWebRequestSink.cs`
- Test: `Assets/Tests/PlayMode/OfflineQueueTests.cs`

**Interfaces:**
- Consumes: `SessionPayload` from Task 8
- Produces:
  - `interface ITelemetrySink` with `IEnumerator Send(SessionPayload payload, Action<bool> onComplete)`
  - `sealed class StubSink : ITelemetrySink`
  - `static class OfflineQueue` with `void Enqueue(string json)`, `IReadOnlyList<string> PeekAll()`, `void RemoveFirst()`, `void Clear()`, `int Count`, `const int MaxSessions`
  - `sealed class UnityWebRequestSink : ITelemetrySink` with constructor `(string baseUrl, MonoBehaviour host)` and `IEnumerator FlushQueue()`

- [ ] **Step 1: Write the failing offline queue tests**

Create `Assets/Tests/PlayMode/OfflineQueueTests.cs`:

```csharp
using NUnit.Framework;
using OneBack.Telemetry;
using UnityEngine;

namespace OneBack.Tests
{
    public class OfflineQueueTests
    {
        [SetUp]
        public void SetUp() => OfflineQueue.Clear();

        [TearDown]
        public void TearDown() => OfflineQueue.Clear();

        [Test]
        public void StartsEmpty()
        {
            Assert.AreEqual(0, OfflineQueue.Count);
            Assert.AreEqual(0, OfflineQueue.PeekAll().Count);
        }

        [Test]
        public void EnqueuePreservesOrder()
        {
            OfflineQueue.Enqueue("{\"a\":1}");
            OfflineQueue.Enqueue("{\"b\":2}");

            var all = OfflineQueue.PeekAll();
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual("{\"a\":1}", all[0]);
            Assert.AreEqual("{\"b\":2}", all[1]);
        }

        [Test]
        public void RemoveFirstDropsTheOldestEntry()
        {
            OfflineQueue.Enqueue("first");
            OfflineQueue.Enqueue("second");
            OfflineQueue.RemoveFirst();

            Assert.AreEqual(1, OfflineQueue.Count);
            Assert.AreEqual("second", OfflineQueue.PeekAll()[0]);
        }

        [Test]
        public void RemoveFirstOnAnEmptyQueueIsSafe()
        {
            Assert.DoesNotThrow(OfflineQueue.RemoveFirst);
            Assert.AreEqual(0, OfflineQueue.Count);
        }

        [Test]
        public void QueueIsCappedAndEvictsTheOldest()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions + 5; i++)
                OfflineQueue.Enqueue($"session-{i}");

            Assert.AreEqual(OfflineQueue.MaxSessions, OfflineQueue.Count);

            // The five oldest were evicted, so the first survivor is session-5.
            Assert.AreEqual("session-5", OfflineQueue.PeekAll()[0]);
        }

        [Test]
        public void SurvivesAReloadOfTheStaticState()
        {
            OfflineQueue.Enqueue("persisted");
            PlayerPrefs.Save();

            OfflineQueue.ReloadForTests();
            Assert.AreEqual(1, OfflineQueue.Count);
            Assert.AreEqual("persisted", OfflineQueue.PeekAll()[0]);
        }

        [Test]
        public void EntriesContainingSeparatorCharactersRoundTrip()
        {
            // The queue must not be corrupted by JSON that happens to contain its delimiter.
            var tricky = "{\"note\":\"a\\u001Fb\",\"x\":1}";
            OfflineQueue.Enqueue(tricky);
            OfflineQueue.ReloadForTests();
            Assert.AreEqual(tricky, OfflineQueue.PeekAll()[0]);
        }
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.OfflineQueueTests"
```

Expected: compile error — `OfflineQueue` does not exist.

- [ ] **Step 3: Write the sink interface and stub**

Create `Assets/Scripts/Telemetry/ITelemetrySink.cs`:

```csharp
using System;
using System.Collections;
using OneBack.Core;

namespace OneBack.Telemetry
{
    /// <summary>
    /// The transport seam. The game never knows how a payload reaches the platform, which
    /// is what lets the backend's envelope change without touching game code. See spec 9.1.
    /// </summary>
    public interface ITelemetrySink
    {
        /// <summary>
        /// Delivers one session. Coroutine-based because WebGL has no threads.
        /// <paramref name="onComplete"/> receives true on success.
        /// Must never throw - a failed send is a logged event, not a crashed session.
        /// </summary>
        IEnumerator Send(SessionPayload payload, Action<bool> onComplete);
    }
}
```

Create `Assets/Scripts/Telemetry/StubSink.cs`:

```csharp
using System;
using System.Collections;
using Newtonsoft.Json;
using OneBack.Core;
using UnityEngine;

namespace OneBack.Telemetry
{
    /// <summary>
    /// Logs the payload and reports success. Used until the backend endpoint exists -
    /// see structure.md open item 3.
    /// </summary>
    public sealed class StubSink : ITelemetrySink
    {
        public string LastJson { get; private set; }

        public IEnumerator Send(SessionPayload payload, Action<bool> onComplete)
        {
            LastJson = JsonConvert.SerializeObject(payload, Formatting.Indented);
            Debug.Log($"[OneBack] Telemetry (stub):\n{LastJson}");
            yield return null;
            onComplete?.Invoke(true);
        }
    }
}
```

- [ ] **Step 4: Write the offline queue**

Create `Assets/Scripts/Telemetry/OfflineQueue.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OneBack.Telemetry
{
    /// <summary>
    /// FIFO of undelivered session payloads, persisted through PlayerPrefs.
    ///
    /// On WebGL, PlayerPrefs maps to IndexedDB, which the browser is free to clear. This
    /// queue is therefore BEST EFFORT - see spec section 5. It improves delivery odds; it
    /// does not guarantee them, and nothing downstream should assume otherwise.
    /// </summary>
    public static class OfflineQueue
    {
        private const string PrefsKey = "oneback_offline_queue";

        /// <summary>ASCII unit separator - never appears in JSON produced by Newtonsoft.</summary>
        private const char Separator = '\u001F';

        /// <summary>Oldest entries are evicted beyond this.</summary>
        public const int MaxSessions = 20;

        private static List<string> _entries;

        private static List<string> Entries
        {
            get
            {
                if (_entries == null) Load();
                return _entries;
            }
        }

        public static int Count => Entries.Count;

        public static void Enqueue(string json)
        {
            if (string.IsNullOrEmpty(json)) return;

            // Escape any separator that somehow appears inside the payload, so a value
            // containing it cannot split one entry into two.
            Entries.Add(json.Replace(Separator.ToString(), "\\u001F"));

            while (Entries.Count > MaxSessions) Entries.RemoveAt(0);
            Save();
        }

        public static IReadOnlyList<string> PeekAll() =>
            Entries.Select(e => e.Replace("\\u001F", Separator.ToString())).ToList();

        public static void RemoveFirst()
        {
            if (Entries.Count == 0) return;
            Entries.RemoveAt(0);
            Save();
        }

        public static void Clear()
        {
            _entries = new List<string>();
            PlayerPrefs.DeleteKey(PrefsKey);
            PlayerPrefs.Save();
        }

        /// <summary>Test hook: drops the in-memory copy and re-reads from PlayerPrefs.</summary>
        public static void ReloadForTests()
        {
            _entries = null;
            Load();
        }

        private static void Load()
        {
            var raw = PlayerPrefs.GetString(PrefsKey, string.Empty);
            _entries = string.IsNullOrEmpty(raw)
                ? new List<string>()
                : raw.Split(Separator).Where(s => s.Length > 0).ToList();
        }

        private static void Save()
        {
            PlayerPrefs.SetString(PrefsKey, string.Join(Separator.ToString(), _entries));
            PlayerPrefs.Save();
        }
    }
}
```

- [ ] **Step 5: Write the real transport**

Create `Assets/Scripts/Telemetry/UnityWebRequestSink.cs`:

```csharp
using System;
using System.Collections;
using System.Text;
using Newtonsoft.Json;
using OneBack.Core;
using OneBack.Platform;
using UnityEngine;
using UnityEngine.Networking;

namespace OneBack.Telemetry
{
    /// <summary>
    /// Posts one batched payload per session, with bounded retry, falling back to the
    /// offline queue. See spec section 9.2.
    ///
    /// UnityWebRequest rather than System.Net.Http: the latter does not function in WebGL.
    /// </summary>
    public sealed class UnityWebRequestSink : ITelemetrySink
    {
        private const int TimeoutSeconds = 10;
        private static readonly float[] BackoffSeconds = { 1f, 2f, 4f };

        private readonly string _endpoint;

        public UnityWebRequestSink(string baseUrl)
        {
            _endpoint = $"{baseUrl.TrimEnd('/')}/api/sessions/log";
        }

        public IEnumerator Send(SessionPayload payload, Action<bool> onComplete)
        {
            // Adapt at the edge: the domain payload stays readable, and any envelope the
            // platform requires is applied here. See spec 9.1 and structure.md open item 4.
            string json = JsonConvert.SerializeObject(payload);

            bool delivered = false;

            for (int attempt = 0; attempt <= BackoffSeconds.Length && !delivered; attempt++)
            {
                if (attempt > 0)
                    yield return new WaitForSecondsRealtime(BackoffSeconds[attempt - 1]);

                yield return PostOnce(json, success => delivered = success);
            }

            if (!delivered)
            {
                OfflineQueue.Enqueue(json);
                Debug.LogWarning($"[OneBack] Telemetry send failed; queued for retry " +
                                 $"({OfflineQueue.Count} pending).");
            }

            onComplete?.Invoke(delivered);
        }

        private IEnumerator PostOnce(string json, Action<bool> onResult)
        {
            using (var request = new UnityWebRequest(_endpoint, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = TimeoutSeconds;

                yield return request.SendWebRequest();

                bool ok = request.result == UnityWebRequest.Result.Success;
                if (!ok)
                    Debug.LogWarning($"[OneBack] POST {_endpoint} failed: " +
                                     $"{request.result} {request.responseCode} {request.error}");

                onResult?.Invoke(ok);
            }
        }

        /// <summary>
        /// Drains the offline queue. Called at boot, before the new session starts, so a
        /// patient never waits on someone else's undelivered data.
        /// </summary>
        public IEnumerator FlushQueue()
        {
            int pending = OfflineQueue.Count;
            if (pending == 0) yield break;

            Debug.Log($"[OneBack] Flushing {pending} queued session(s).");

            for (int i = 0; i < pending; i++)
            {
                var all = OfflineQueue.PeekAll();
                if (all.Count == 0) yield break;

                bool ok = false;
                yield return PostOnce(all[0], success => ok = success);

                if (!ok) yield break;   // still offline; keep the rest for next boot
                OfflineQueue.RemoveFirst();
            }
        }

        /// <summary>
        /// Last-chance delivery while the tab is closing. sendBeacon is the only request the
        /// browser guarantees to complete during unload. See spec 9.3.
        /// </summary>
        public void SendAbandonedBeacon(SessionPayload payload)
        {
            payload.SessionStatus = "abandoned";
            WebBridge.SendBeacon(_endpoint, JsonConvert.SerializeObject(payload));
        }
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.OfflineQueueTests"
```

Expected: 7 tests, all PASS.

- [ ] **Step 7: Commit**

```bash
git add Assets/Scripts/Telemetry Assets/Tests/PlayMode/OfflineQueueTests.cs
git commit -m "feat(telemetry): add sink seam, offline queue and UnityWebRequest transport" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 15: Session controller and visibility handling

**Spec:** §8.1 and §8.4 (screen flow), §9.3 (backgrounding, abandonment), §7 (both scores at session end)

This is the task that turns a pile of tested parts into a game.

**Files:**
- Create: `Assets/Scripts/Session/VisibilityWatcher.cs`
- Create: `Assets/Scripts/Session/SessionController.cs`
- Modify: `Assets/Editor/BuildMainGameScene.cs` — attach the controller
- Test: `Assets/Tests/PlayMode/SessionFlowTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 2-14
- Produces:
  - `sealed class VisibilityWatcher : MonoBehaviour` with `event Action<bool> VisibilityChanged`, `bool IsVisible`
  - `sealed class SessionController : MonoBehaviour` with `enum Phase { Boot, Instructions, Practice, Ready, Scored, Summary, Error }`, `Phase CurrentPhase`, `void BeginSession()`, `IReadOnlyList<TrialResult> AllTrials`, `ITelemetrySink Sink` (settable before `BeginSession`)

- [ ] **Step 1: Write the failing flow tests**

Create `Assets/Tests/PlayMode/SessionFlowTests.cs`:

```csharp
using System.Collections;
using System.Linq;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Session;
using OneBack.Telemetry;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace OneBack.Tests
{
    public class SessionFlowTests
    {
        private SessionController _controller;
        private StubSink _sink;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Loaded by name through the runtime SceneManager, not EditorSceneManager:
            // referencing UnityEditor here would force this whole assembly to be
            // Editor-only and it could no longer run as a PlayMode suite.
            // BuildMainGameScene registers MainGame as build scene 0, which is what makes
            // this name resolve.
            yield return SceneManager.LoadSceneAsync("MainGame", LoadSceneMode.Single);

            _controller = Object.FindFirstObjectByType<SessionController>();
            Assert.IsNotNull(_controller, "MainGame.unity must contain a SessionController");

            // Start() has already kicked off one session at full speed. Configuring the
            // controller and calling BeginSession() below stops it and restarts cleanly -
            // BeginSession does StopAllCoroutines and clears the trial list.
            _sink = new StubSink();
            _controller.Sink = _sink;
            _controller.TimeScaleForTests = 0.01f;   // 100x faster
            _controller.QueryOverrideForTests = "?patient_id=test-patient&tier=2";
        }

        /// <summary>Answers every prompt until the controller reaches Summary or Error.</summary>
        private IEnumerator PlayThrough(Answer answer, float timeoutSeconds = 60f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (_controller.CurrentPhase != SessionController.Phase.Summary &&
                   _controller.CurrentPhase != SessionController.Phase.Error)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"stuck in {_controller.CurrentPhase}");

                if (_controller.CurrentPhase == SessionController.Phase.Instructions ||
                    _controller.CurrentPhase == SessionController.Phase.Ready)
                {
                    _controller.AdvanceFromGateForTests();
                }
                else if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                {
                    _controller.Runner.SubmitAnswer(answer);
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AFullSessionReachesTheSummaryScreen()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.AreEqual(SessionController.Phase.Summary, _controller.CurrentPhase);
        }

        [UnityTest]
        public IEnumerator AFullSessionRunsFourPracticeAndTwentyScoredTrials()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            Assert.AreEqual(4, _controller.AllTrials.Count(t => t.Plan.IsPractice));
            Assert.AreEqual(20, _controller.AllTrials.Count(t => !t.Plan.IsPractice));
        }

        [UnityTest]
        public IEnumerator PracticeTrialsNeverReachTheClinicalScore()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_controller.Config, scored);

            // Answering No to everything: 6 targets missed, 14 non-targets correctly rejected.
            Assert.AreEqual(0, clinical.Hits);
            Assert.AreEqual(6, clinical.Misses);
            Assert.AreEqual(14, clinical.CorrectRejections);
            Assert.AreEqual(20, clinical.ValidTrials);
        }

        [UnityTest]
        public IEnumerator AlwaysAnsweringNoIsCaughtByCriterionDespiteSeventyPercentAccuracy()
        {
            // This is the failure mode the original random-card spec could not detect.
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);

            var scored = _controller.AllTrials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_controller.Config, scored);

            Assert.AreEqual(70.0, clinical.AccuracyPercent, 0.01, "accuracy alone looks passable");
            Assert.Less(clinical.DPrime, 0.5, "but d-prime shows no sensitivity");
            Assert.Greater(clinical.CriterionC, 0.5, "and criterion exposes the No bias");
        }

        [UnityTest]
        public IEnumerator TelemetryIsSentExactlyOnceAtSessionEnd()
        {
            _controller.BeginSession();
            yield return PlayThrough(Answer.No);
            yield return new WaitForSecondsRealtime(0.5f);

            Assert.IsNotNull(_sink.LastJson, "a payload must have been sent");
            StringAssert.Contains("\"game_code\": \"ONE_BACK_TASK\"", _sink.LastJson);
            StringAssert.Contains("\"session_status\": \"completed\"", _sink.LastJson);
        }

        [UnityTest]
        public IEnumerator MissingPatientIdShowsTheErrorScreenAndRunsNoTrials()
        {
            _controller.QueryOverrideForTests = "?tier=2";
            _controller.BeginSession();

            yield return new WaitForSecondsRealtime(0.5f);

            Assert.AreEqual(SessionController.Phase.Error, _controller.CurrentPhase);
            Assert.AreEqual(0, _controller.AllTrials.Count);
        }

        [UnityTest]
        public IEnumerator LosingVisibilityMidTrialInvalidatesThatTrialOnly()
        {
            _controller.QueryOverrideForTests = "?patient_id=test-patient&tier=2";
            _controller.BeginSession();

            // Wait until the scored block is under way, then hide the tab once.
            float deadline = Time.realtimeSinceStartup + 30f;
            while (_controller.CurrentPhase != SessionController.Phase.Scored)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("never reached Scored");
                if (_controller.CurrentPhase == SessionController.Phase.Instructions ||
                    _controller.CurrentPhase == SessionController.Phase.Ready)
                    _controller.AdvanceFromGateForTests();
                else if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                    _controller.Runner.SubmitAnswer(Answer.No);
                yield return null;
            }

            while (!_controller.Runner.IsAwaitingResponse) yield return null;
            _controller.OnVisibilityChangedForTests(false);
            _controller.OnVisibilityChangedForTests(true);

            yield return PlayThrough(Answer.No);

            var invalidated = _controller.AllTrials.Count(t => t.Outcome == TrialOutcome.Invalidated);
            Assert.AreEqual(1, invalidated, "exactly the in-flight trial should be invalidated");
        }
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

```
tests-run  testMode: "PlayMode"  testClass: "OneBack.Tests.SessionFlowTests"
```

Expected: compile error — `SessionController` does not exist.

- [ ] **Step 3: Write the visibility watcher**

Create `Assets/Scripts/Session/VisibilityWatcher.cs`:

```csharp
using System;
using OneBack.Platform;
using UnityEngine;

namespace OneBack.Session
{
    /// <summary>
    /// Reports when the browser tab is hidden or shown.
    ///
    /// In a real build the browser drives this through a jslib listener. In the Editor,
    /// Unity's own focus callbacks stand in so the behaviour is exercisable without building.
    /// </summary>
    public sealed class VisibilityWatcher : MonoBehaviour
    {
        /// <summary>Fixed name so the jslib bridge can address this object by SendMessage.</summary>
        public const string ObjectName = "VisibilityWatcher";

        public event Action<bool> VisibilityChanged;

        public bool IsVisible { get; private set; } = true;

        private void Awake()
        {
            gameObject.name = ObjectName;
            WebBridge.RegisterVisibilityCallback(ObjectName, nameof(OnBrowserVisibility));
        }

        /// <summary>Called from JavaScript with "hidden" or "visible".</summary>
        public void OnBrowserVisibility(string state) => Set(state == "visible");

#if UNITY_EDITOR
        private void OnApplicationFocus(bool hasFocus) => Set(hasFocus);
#endif

        private void Set(bool visible)
        {
            if (visible == IsVisible) return;
            IsVisible = visible;
            VisibilityChanged?.Invoke(visible);
        }

        /// <summary>Test hook: drives the same path the browser would.</summary>
        public void SetForTests(bool visible) => Set(visible);
    }
}
```

- [ ] **Step 4: Write the session controller**

Create `Assets/Scripts/Session/SessionController.cs`:

```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OneBack.Core;
using OneBack.Platform;
using OneBack.Presentation;
using OneBack.Telemetry;
using UnityEngine;

namespace OneBack.Session
{
    /// <summary>
    /// Drives the session: Boot -> Instructions -> Practice -> Ready -> Scored -> Summary.
    /// See spec sections 8.1 and 8.4.
    /// </summary>
    public sealed class SessionController : MonoBehaviour
    {
        public enum Phase { Boot, Instructions, Practice, Ready, Scored, Summary, Error }

        [SerializeField] private ScreenRefs _refs;
        [SerializeField] private string _apiBaseUrl = "";

        private CardView _cardView;
        private VisibilityWatcher _visibility;
        private GameScorer _gameScorer;
        private readonly List<TrialResult> _trials = new List<TrialResult>();

        private SessionContext _context;
        private DateTime _startedAt;
        private bool _gateReleased;
        private bool _sessionEnded;

        public Phase CurrentPhase { get; private set; } = Phase.Boot;
        public TrialRunner Runner { get; private set; }
        public TierConfig Config => _context?.Config;
        public IReadOnlyList<TrialResult> AllTrials => _trials;

        /// <summary>Swapped for a stub in tests; defaults to the real transport.</summary>
        public ITelemetrySink Sink { get; set; }

        /// <summary>Test hooks.</summary>
        public float TimeScaleForTests { get; set; } = 1f;
        public string QueryOverrideForTests { get; set; }

        private void Awake()
        {
            if (_refs == null) _refs = FindFirstObjectByType<ScreenRefs>();

            _cardView = gameObject.AddComponent<CardView>();
            _cardView.Bind(_refs.CardImage, _refs.Catalog);

            Runner = gameObject.AddComponent<TrialRunner>();

            var watcherGo = new GameObject(VisibilityWatcher.ObjectName);
            _visibility = watcherGo.AddComponent<VisibilityWatcher>();
            _visibility.VisibilityChanged += OnVisibilityChanged;

            WireButtons();
        }

        private void Start()
        {
            if (Sink == null && !string.IsNullOrEmpty(_apiBaseUrl))
                Sink = new UnityWebRequestSink(_apiBaseUrl);
            if (Sink == null)
                Sink = new StubSink();

            BeginSession();
        }

        public void BeginSession()
        {
            StopAllCoroutines();
            _trials.Clear();
            _sessionEnded = false;
            StartCoroutine(RunSession());
        }

        private IEnumerator RunSession()
        {
            CurrentPhase = Phase.Boot;
            _refs.Show(_refs.BootScreen);

            // Assets must be verified before a patient sees anything. A sprite that goes
            // missing mid-session would corrupt a trial. See spec 9.3.
            if (!_refs.Catalog.TryValidate(out var assetError))
            {
                Fail(Strings.ErrorAssets, $"asset validation failed: {assetError}");
                yield break;
            }

            var query = QueryOverrideForTests ?? WebBridge.GetQueryString();
            _context = SessionContext.FromQueryString(query);

            // A session without identity is unusable data - refuse rather than orphan it.
            if (!_context.IsValid)
            {
                Fail(Strings.ErrorMissingPatient, _context.ValidationError);
                yield break;
            }

            // Drain anything left over from a previous session before this patient starts.
            if (Sink is UnityWebRequestSink real) yield return real.FlushQueue();

            Runner.Bind(_refs, _context.Config, _cardView);
            Runner.TimeScaleForTests = TimeScaleForTests;
            _gameScorer = new GameScorer(_context.Config);
            _startedAt = DateTime.UtcNow;

            yield return ShowInstructions();
            yield return RunBlock(practice: true);
            yield return ShowReady();
            yield return RunBlock(practice: false);
            yield return ShowSummary();
        }

        private IEnumerator ShowInstructions()
        {
            CurrentPhase = Phase.Instructions;
            _refs.Show(_refs.InstructionsScreen);
            _refs.InstructionsTitleText.text = Strings.InstructionsTitle;
            _refs.InstructionsBodyText.text = Strings.InstructionsBody(_context.Config.NBack);

            yield return WaitForGate();
        }

        private IEnumerator ShowReady()
        {
            CurrentPhase = Phase.Ready;
            _refs.Show(_refs.ReadyScreen);
            _refs.ReadyTitleText.text = Strings.ReadyTitle;
            SetButtonLabel(_refs.ReadyButton, Strings.ReadyButton);

            yield return WaitForGate();
        }

        private IEnumerator RunBlock(bool practice)
        {
            CurrentPhase = practice ? Phase.Practice : Phase.Scored;
            _refs.Show(_refs.TrialScreen);

            SetButtonLabel(_refs.YesButton, Strings.Yes);
            SetButtonLabel(_refs.NoButton, Strings.No);
            _refs.PracticeBadge.text = practice ? Strings.PracticeBadge : string.Empty;

            var schedule = SequenceGenerator.Generate(_context.Config, _context.Seed, practice);
            int total = schedule.Trials.Count;

            for (int i = 0; i < total; i++)
            {
                _refs.CounterText.text = Strings.Counter(i + 1, total);
                _refs.ScoreText.text = practice
                    ? string.Empty
                    : $"{Strings.ScoreLabel} {_gameScorer.DisplayPoints}";

                TrialResult result = null;
                yield return Runner.Run(schedule.Trials[i], r => result = r);

                _trials.Add(result);

                if (!practice) _gameScorer.Apply(result);

                if (practice)
                {
                    _refs.FeedbackText.text = Strings.PracticeCoaching(
                        result.Outcome, _refs.Catalog.GetName(result.Plan.ReferenceCardIndex));
                    yield return new WaitForSecondsRealtime(
                        _context.Config.FeedbackMs / 1000f * TimeScaleForTests);
                    _refs.FeedbackText.text = string.Empty;
                }
            }
        }

        private IEnumerator ShowSummary()
        {
            CurrentPhase = Phase.Summary;
            _sessionEnded = true;
            _refs.Show(_refs.SummaryScreen);

            var scored = _trials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_context.Config, scored);

            _refs.SummaryTitleText.text = Strings.SummaryTitle;
            _refs.SummaryDetailText.text =
                Strings.SummaryCorrect(clinical.Hits + clinical.CorrectRejections, scored.Count)
                + "\n"
                + Strings.SummaryScore(_gameScorer.DisplayPoints);

            // The patient is never blocked on the network: the summary is already on screen.
            yield return Sink.Send(BuildPayload("completed"), _ => { });
        }

        private SessionPayload BuildPayload(string status) => PayloadBuilder.Build(
            new SessionPayloadInput
            {
                SessionId = _context.SessionId,
                PatientId = _context.PatientId,
                Tier = _context.Config.Tier,
                TierDefaulted = _context.TierDefaulted,
                Config = _context.Config,
                Seed = _context.Seed,
                StartedAt = _startedAt,
                EndedAt = DateTime.UtcNow,
                SessionStatus = status,
                AppVersion = Application.version,
                AllTrials = _trials,
                TotalPoints = _gameScorer.TotalPoints,
                BestStreak = _gameScorer.BestStreak,
                CardNamer = i => _refs.Catalog.GetName(i)
            });

        private IEnumerator WaitForGate()
        {
            _gateReleased = false;
            while (!_gateReleased) yield return null;
        }

        /// <summary>Wired to the Ready button, and called directly by tests.</summary>
        public void AdvanceFromGateForTests() => _gateReleased = true;

        private void OnVisibilityChanged(bool visible)
        {
            // The patient never saw the in-flight trial, so end it as Invalidated rather
            // than letting it time out into a Miss they had no chance at. See spec 9.3.
            if (!visible && Runner != null && Runner.IsAwaitingResponse)
                Runner.InvalidateCurrentTrial();

            // Tab closing mid-session: best-effort partial delivery, clearly labelled.
            if (!visible && !_sessionEnded && _context != null && _context.IsValid
                && Sink is UnityWebRequestSink real && _trials.Count > 0)
            {
                real.SendAbandonedBeacon(BuildPayload("abandoned"));
            }
        }

        /// <summary>Test hook: drives the same path the browser would.</summary>
        public void OnVisibilityChangedForTests(bool visible) => OnVisibilityChanged(visible);

        private void Fail(string patientMessage, string logDetail)
        {
            CurrentPhase = Phase.Error;
            _refs.Show(_refs.ErrorScreen);
            _refs.ErrorText.text = patientMessage;
            Debug.LogError($"[OneBack] {logDetail}");
        }

        private void WireButtons()
        {
            _refs.YesButton.onClick.AddListener(() => Runner.SubmitAnswer(Answer.Yes));
            _refs.NoButton.onClick.AddListener(() => Runner.SubmitAnswer(Answer.No));
            _refs.ReadyButton.onClick.AddListener(() => _gateReleased = true);
        }

        private static void SetButtonLabel(UnityEngine.UI.Button button, string text)
        {
            var label = button.GetComponentInChildren<TMPro.TMP_Text>();
            if (label != null) label.text = text;
        }
    }
}
```

- [ ] **Step 5: Attach the controller in the scene builder**

In `Assets/Editor/BuildMainGameScene.cs`, inside `Build()`, immediately after `refs.Show(refs.BootScreen);` add:

```csharp
            var controllerGo = new GameObject("SessionController");
            var controller = controllerGo.AddComponent<OneBack.Session.SessionController>();
            var so = new SerializedObject(controller);
            so.FindProperty("_refs").objectReferenceValue = refs;
            so.FindProperty("_apiBaseUrl").stringValue = "";   // stub sink until the backend exists
            so.ApplyModifiedPropertiesWithoutUndo();
```

Then rebuild the scene: **OneBack → Build MainGame Scene**.

- [ ] **Step 6: Run the tests to verify they pass**

```
tests-run  testMode: "PlayMode"  testAssembly: "OneBack.Runtime.Tests"
```

Expected: all PlayMode tests PASS.

`AlwaysAnsweringNoIsCaughtByCriterionDespiteSeventyPercentAccuracy` is the one to watch — it is the executable proof that the redesign fixed the original spec's central flaw. Under the old random-card scheme this strategy scored near 100%; now it scores 70% accuracy with d-prime near zero and a criterion that names the bias.

- [ ] **Step 7: Commit**

```bash
git add Assets/Scripts/Session Assets/Editor/BuildMainGameScene.cs Assets/Scenes/MainGame.unity Assets/Tests/PlayMode/SessionFlowTests.cs
git commit -m "feat(session): add session controller, screen flow and visibility invalidation" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

---

## Task 16: WebGL build and device verification

**Spec:** §5 (platform constraints), §9.4 (manual on-device checks)

**Files:**
- Modify: `ProjectSettings/ProjectSettings.asset` (via editor script)
- Create: `Assets/Editor/BuildWebGL.cs`
- Create: `docs/device-checklist.md`

**Interfaces:**
- Consumes: everything
- Produces: a WebGL build at `Builds/WebGL/`

- [ ] **Step 1: Write the build script**

Create `Assets/Editor/BuildWebGL.cs`:

```csharp
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OneBack.EditorTools
{
    public static class BuildWebGL
    {
        private const string OutputPath = "Builds/WebGL";

        [MenuItem("OneBack/Configure WebGL Settings")]
        public static void Configure()
        {
            PlayerSettings.companyName = "MCI Cognitive Therapy Platform";
            PlayerSettings.productName = "One Back Task";
            PlayerSettings.bundleVersion = "1.0.0";

            // Brotli needs server content-encoding headers that a clinic host may not set.
            // Gzip is universally understood and still cuts the download substantially.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.decompressionFallback = true;

            // Exceptions cost size but a silent failure in a clinical instrument is worse.
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;

            PlayerSettings.WebGL.template = "PROJECT:Default";
            PlayerSettings.runInBackground = false;
            PlayerSettings.SetApiCompatibilityLevel(
                NamedBuildTarget.WebGL, ApiCompatibilityLevel.NET_Standard_2_1);
            PlayerSettings.stripEngineCode = true;

            // The card atlas and font atlas dominate the download; no need for mip chains.
            QualitySettings.globalTextureMipmapLimit = 0;

            AssetDatabase.SaveAssets();
            Debug.Log("[OneBack] WebGL player settings configured.");
        }

        [MenuItem("OneBack/Build WebGL")]
        public static void Build()
        {
            Configure();

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/MainGame.unity" },
                locationPathName = OutputPath,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
                Debug.Log($"[OneBack] WebGL build succeeded: " +
                          $"{summary.totalSize / 1024 / 1024} MB at {OutputPath}");
            else
                Debug.LogError($"[OneBack] WebGL build {summary.result} " +
                               $"with {summary.totalErrors} error(s)");
        }
    }
}
```

- [ ] **Step 2: Switch platform**

`BuildMainGameScene` already registered `MainGame.unity` as build scene 0, so **File → Build Settings** should show it alone in the list — confirm that, then select **Web** as the platform and click **Switch Platform**. The switch reimports every asset and takes several minutes on first run.

Then run **OneBack → Configure WebGL Settings**.

- [ ] **Step 3: Build**

Run **OneBack → Build WebGL**, or via MCP `reflection-method-call` on `OneBack.EditorTools.BuildWebGL.Build`.

Expected: `Builds/WebGL/` containing `index.html` and a `Build/` folder. Note the reported size — the Thai font atlas and 22 card textures dominate it.

- [ ] **Step 4: Serve and open with a patient context**

WebGL cannot be opened from `file://` — it needs an HTTP server for the compressed data files.

```bash
cd "D:/Claude/Card game/OneBackTask-Game/Builds/WebGL"
python -m http.server 8080
```

Open `http://localhost:8080/?patient_id=test-001&tier=2` in a browser. Then verify each tier: `&tier=1`, `&tier=3`.

- [ ] **Step 5: Write the device checklist**

Create `docs/device-checklist.md`:

```markdown
# One Back Task — Device Verification Checklist

Automated tests cannot cover these. Run the whole list on a real tablet before any
patient-facing release. Spec reference: structure.md section 9.4.

## Setup
- [ ] Build served over HTTP (not file://), reachable from the tablet
- [ ] Opened as `?patient_id=<id>&tier=<1|2|3>`

## Layout — run in BOTH orientations
- [ ] Portrait: card fully visible, not cropped, not overlapping the buttons
- [ ] Landscape: same
- [ ] YES and NO are each at least a quarter of the screen width
- [ ] Both buttons are comfortably tappable with a thumb, one-handed
- [ ] Nothing is clipped by a browser chrome bar or a notch
- [ ] No horizontal page scroll at any point

## Thai typography
- [ ] Every screen renders Thai — no boxes, no missing glyphs
- [ ] Tone marks and upper vowels are NOT clipped by the line above
- [ ] No mid-word line breaks anywhere
- [ ] Text is legible at arm's length (the realistic viewing distance for a seated patient)

## Trial mechanics
- [ ] Tier 1: reference card, then card back, then probe — the card back gap is visible
- [ ] Tier 1: a MATCH trial does not simply leave the same image on screen
- [ ] Tier 2 and 3: only one card per trial
- [ ] YES/NO appear only after the card is hidden
- [ ] Taps before the prompt do nothing
- [ ] Not answering produces "หมดเวลา" and the session continues

## Session flow
- [ ] Instructions → 4 practice trials → Ready → 20 scored trials → Summary
- [ ] Practice trials show the แบบฝึกหัด badge; scored trials do not
- [ ] Practice coaching never mentions lures or the sequence structure
- [ ] The counter reads ข้อ 1 / 20 … ข้อ 20 / 20 during the scored block

## Interruption handling
- [ ] Switch tabs mid-trial, return: that trial is skipped, the session continues
- [ ] Lock the tablet mid-trial, unlock: same
- [ ] The skipped trial does not appear as a wrong answer in the summary

## Telemetry
- [ ] With the network on: payload posts once at session end
- [ ] With the network off: session completes normally and the summary still appears
- [ ] Reconnect and reload: the queued session flushes
- [ ] Close the tab mid-session: an `abandoned` payload arrives (check server logs)

## Failure modes
- [ ] Open with no `patient_id`: the error screen appears and no trials run
- [ ] Open with `tier=99`: the session runs at tier 1 and `tier_defaulted` is set

## Performance
- [ ] First load completes in a reasonable time on the clinic's actual connection
- [ ] No visible stutter between trials
- [ ] Reaction times in telemetry look plausible (typically 400–1500ms), not clamped or zero
```

- [ ] **Step 6: Commit**

```bash
git add Assets/Editor/BuildWebGL.cs docs/device-checklist.md ProjectSettings
git commit -m "build: add WebGL build script and device verification checklist" -m "Co-Authored-By: Claude Opus 5 <noreply@anthropic.com>"
```

- [ ] **Step 7: Run the full suite one final time**

```
tests-run  testMode: "EditMode"  testAssembly: "OneBack.Core.Tests"
tests-run  testMode: "PlayMode"  testAssembly: "OneBack.Runtime.Tests"
```

Expected: all EditMode and PlayMode tests PASS, with zero failures and zero skips.

> Do not treat a specific total as the pass condition. The per-task counts above are the
> as-planned figures; review fix rounds legitimately add tests (Task 3's vendored PRNG and
> golden tests alone added 10, Task 4's input guards added 13). The suite grows as defects are
> found, which is the process working. The pass condition is **zero failures**, not a target
> number — and the count must never *decrease*, which would mean a test was lost.

---

## Spec Coverage

| Spec section | Covered by |
|---|---|
| §1 decisions 1-3 (tier ladder) | Task 2 |
| §1 decision 4 (20 trials, 6 targets) | Task 3 |
| §1 decision 5 (two scores) | Tasks 6, 7 |
| §1 decision 6 (WebGL tablet) | Tasks 13, 16 |
| §1 decision 7 (practice block) | Tasks 3, 15 |
| §1 decision 8 (Thai) | Task 10 |
| §1 decision 9 (lures) | Task 3 |
| §2 unifying insight | Task 2 |
| §3 module layout + boundary rules | Task 1 |
| §4 data flow, seed logged | Tasks 3, 13, 15 |
| §5 platform constraints | Tasks 1, 13, 14, 16 |
| §6.1 blank gap | Task 12 |
| §6.2 sequence constraints | Task 3 |
| §6.3 lures | Task 3 |
| §6.4 timing | Tasks 2, 12 |
| §6.5 Stopwatch RT | Task 12 |
| §6.6 classification + overrides | Task 5 |
| §7.1 game score | Task 6 |
| §7.2 clinical score | Task 7 |
| §7.3 normalized score | Task 7 |
| §8.1-8.2 scene and canvas | Task 11 |
| §8.3 card back in blanks | Tasks 9, 12 |
| §8.4 six screens | Tasks 11, 15 |
| §8.5 lures invisible | Tasks 10, 12 |
| §8.6-8.7 typography and copy | Task 10 |
| §8.8 accessibility | Tasks 10, 11 |
| §9.1 payload | Task 8 |
| §9.2 send policy | Task 14 |
| §9.3 error handling | Tasks 9, 13, 15 |
| §9.4 test plan | Tasks 3-15, plus Task 16 for device checks |
| §10 corrections | Tasks 3, 6, 9, 12, 13, 14 |

