# Guided Tutorial VN Dialogue Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a Persona-4-style visual-novel dialogue overlay ("Dobby") that (1) teaches the one-back mechanic once, interactively, via a tap-gated demo trial that retries on a wrong answer until the player gets it right, then (2) narrates the 4 real (unscored) Practice trials, then (3) closes out before the scored Ready screen — exactly as specified in `docs/practice-tutorial-script.md`.

**Architecture:** Everything is additive. `TrialRunner.cs` and `SequenceGenerator.cs` are never modified — the real 4-trial Practice block keeps its exact existing behavior, timing, and telemetry. A new plain-C#-class layer (`DialogueController`, `GuidedTutorialRunner`, `PracticeNarrator`), matching the codebase's existing pattern of non-MonoBehaviour UI-logic classes bound to raw `ScreenRefs` fields (the same pattern `CardView` already uses), sits alongside `SessionController`. The Guided Tutorial draws its own demo card pairs directly off `CardCatalog`/`CardView`, bypassing `SequenceGenerator` entirely, so retries never touch the deterministic Trial 1-4 answer key or telemetry. Practice-trial narration runs as a second, parallel `StartCoroutine` alongside the existing `Runner.Run(...)` call, timed off the same `TierConfig`/`_timeScale` values `TrialRunner` already uses — a best-effort visual sync, not a frame-locked one, same tolerance the existing practice-coaching block already accepts.

**Tech Stack:** Unity 6000.5.7f1, C# (NUnit tests, `[Test]`/`[UnityTest]`), TextMeshPro (`TMP_Text`), Unity UI (`Image`, `Button`, `CanvasGroup`).

**Spec:** `docs/practice-tutorial-script.md` (confirmed by the user — this is the locked script driving every dialogue line below).

## Global Constraints

- Practice stays **exactly 4 trials**, Tier 1, unscored — `TrialRunner.cs` and `SequenceGenerator.cs` source is not touched by this plan.
- Existing pinned copy (`Strings.PracticeCoaching`, `Strings.FeedbackFor`, the Thai prompt sentence, `ใช่`/`ไม่ใช่` button labels) keeps rendering exactly as today — the dialogue box is an additional overlay, never a replacement, and `Strings.cs` itself is not modified.
- The Guided Tutorial's demo pairs are drawn via an injectable `Func<int,int> nextInt` RNG, never via `SequenceGenerator.Generate` — this is what keeps the real Trial 1-4 answer key (No/Yes/No/Yes) and telemetry untouched by tutorial retries.
- The Guided Tutorial's answer step (T-07) has **no timeout** — decided in conversation, waits indefinitely.
- A wrong answer in the Guided Tutorial redraws **both** cards fresh and loops back to the "first card" beat — decided in conversation.
- All dialogue strings in this feature are an **English design draft** (confirmed script, not yet localized) — they live in a new `MascotDialogueStrings.cs`, deliberately separate from `Strings.cs`, so they are not subject to `StringsTests`' Thai-glyph/UTF-8/line-width assertions (those test `Strings.cs` specifically). Thai localization is an explicit follow-up, out of scope here.
- Any new `ScreenRefs` field must be wired in `MainGame.unity` or `MainGameSceneTests.EveryScreenRefsFieldIsWiredInTheSavedScene` fails — Task 7 exists specifically to satisfy this.
- Namespaces follow the existing per-folder convention seen in `TrialResult.cs` (`Assets/Scripts/Core/*.cs` → `OneBack.Core`): `Assets/Scripts/Presentation/*.cs` → `OneBack.Presentation`, `Assets/Scripts/Session/*.cs` → `OneBack.Session`. **Verify this against one real neighboring file (e.g. `CardView.cs`, `SessionController.cs`) at the start of Task 2** before trusting it further — if the real namespace differs, use the real one throughout.
- **Assembly definitions (discovered mid-plan, Task 2 — confirmed by reading every `.asmdef` in the project):** `Assets/Scripts/Core/OneBack.Core.asmdef` is a standalone assembly (`OneBack.Core` namespace only, no Unity engine refs). `Assets/Scripts/OneBack.Runtime.asmdef` sits at `Assets/Scripts/` and governs everything under it recursively — `Presentation/` and `Session/` both compile into it, referencing `OneBack.Core` + TextMeshPro + `UnityEngine.UI`. On the test side: `Assets/Tests/EditMode/OneBack.Core.Tests.asmdef` references **only** `OneBack.Core` — any EditMode test referencing `OneBack.Presentation` or `OneBack.Session` types placed in that folder fails with `CS0234`. `Assets/Tests/EditModeScene/OneBack.Presentation.EditorTests.asmdef` is the existing, correct home for EditMode tests needing `OneBack.Runtime` types (references `OneBack.Runtime`, `UnityEngine.UI`, `Unity.InputSystem`, `Unity.TextMeshPro`). `Assets/Tests/PlayMode/OneBack.Runtime.Tests.asmdef` references both `OneBack.Core` and `OneBack.Runtime`, which is why `StringsTests.cs`/`TrialRunnerTests.cs` already compile fine there. **Every PlayMode test file this plan adds (Tasks 3, 5, 6) is correctly placed already; only Task 2's two EditMode test files needed correcting to `Assets/Tests/EditModeScene/`, done below.**

---

## File Structure

**New files:**
- `Assets/Scripts/Presentation/DialogueLine.cs` — plain data type (speaker, portrait key, text).
- `Assets/Scripts/Presentation/MascotDialogueStrings.cs` — every dialogue line from the confirmed script, as static `DialogueLine` properties (mirrors `Strings.cs`'s static-class pattern, kept separate per Global Constraints).
- `Assets/Scripts/Presentation/MascotPortraits.cs` — `ScriptableObject` sprite catalog, `Get(string key) -> Sprite`.
- `Assets/Scripts/Presentation/DialogueController.cs` — drives the dialogue box: shows a line, gates advancement on a tap, same non-MonoBehaviour `Bind(...)` pattern as `CardView`.
- `Assets/Scripts/Session/GuidedTutorialRunner.cs` — the T-01..T-09 walkthrough + retry-on-wrong loop.
- `Assets/Scripts/Session/PracticeNarrator.cs` — Q{n}-A..D narration + Feedback Bank lines for the 4 real practice trials.

**Modified files:**
- `Assets/Scripts/Presentation/ScreenRefs.cs` — add a `[Header("Dialogue")]` block of raw UI fields + a `Portraits:MascotPortraits` field.
- `Assets/Scripts/Session/SessionController.cs` — construct the new objects, run the tutorial before the practice block, run narration alongside each practice trial, run the closing dialogue after the practice block.

**New test files:**
- `Assets/Tests/EditModeScene/MascotPortraitsTests.cs`
- `Assets/Tests/EditModeScene/MascotDialogueStringsTests.cs`
- `Assets/Tests/PlayMode/DialogueControllerTests.cs`
- `Assets/Tests/PlayMode/GuidedTutorialRunnerTests.cs`
- `Assets/Tests/PlayMode/PracticeNarratorTests.cs`

---

### Task 1: Import the mascot portrait sprites

**Files:**
- Create: `Assets/Resources/Mascot/Greeting_cat.png`, `Talk1_cat.png`, `Talk2_cat.png`, `Question_cat.png`, `Think_cat.png`, `Happy_cat.png`, `Ball_cat.png`, `Sad_cat.png`, `Spell_cat.png` (copied from `D:\Claude\Card game\Tarot Cats\`, confirmed to exist with these exact filenames)

**Interfaces:**
- Produces: 9 importable `Sprite` assets at `Resources/Mascot/<Key>` — `Key` is the filename without extension, and these exact 9 keys are what `MascotDialogueStrings.cs` (Task 2) and `MascotPortraits` (Task 2) reference.

- [ ] **Step 1: Copy the source PNGs into the project**

```bash
mkdir -p "D:/Claude/Card game/OneBackTask-Game/Assets/Resources/Mascot"
for f in Greeting_cat Talk1_cat Talk2_cat Question_cat Think_cat Happy_cat Ball_cat Sad_cat Spell_cat; do
  cp "D:/Claude/Card game/Tarot Cats/$f.png" "D:/Claude/Card game/OneBackTask-Game/Assets/Resources/Mascot/$f.png"
done
```

- [ ] **Step 2: Refresh the AssetDatabase**

Use the `assets-refresh` tool (waits for compilation/import to settle).

- [ ] **Step 3: Verify import and set Texture Type to Sprite**

Use `assets-find` with filter `glob:Assets/Resources/Mascot/*.png` to confirm all 9 imported. For each, use `assets-get-data` to check `textureType`; if any imported as `Default` rather than `Sprite (2D and UI)`, use `assets-modify` to set the `TextureImporter`'s `textureType` to `Sprite`, then `assets-refresh` again.

- [ ] **Step 4: Commit**

```bash
cd "D:/Claude/Card game/OneBackTask-Game"
git add Assets/Resources/Mascot
git commit -m "assets: import mascot portrait sprites for the guided tutorial"
```

---

### Task 2: `DialogueLine`, `MascotDialogueStrings`, `MascotPortraits`

**Files:**
- Create: `Assets/Scripts/Presentation/DialogueLine.cs`
- Create: `Assets/Scripts/Presentation/MascotDialogueStrings.cs`
- Create: `Assets/Scripts/Presentation/MascotPortraits.cs`
- Test: `Assets/Tests/EditModeScene/MascotPortraitsTests.cs`
- Test: `Assets/Tests/EditModeScene/MascotDialogueStringsTests.cs`

  **Note on location:** not `Assets/Tests/EditMode/` — that folder's `OneBack.Core.Tests.asmdef`
  only references `OneBack.Core`, and `MascotPortraits`/`MascotDialogueStrings` live in
  `OneBack.Presentation` (part of the `OneBack.Runtime` assembly), so tests referencing them
  placed there fail with `CS0234: The type or namespace name 'Presentation' does not exist in
  the namespace 'OneBack'`. `Assets/Tests/EditModeScene/OneBack.Presentation.EditorTests.asmdef`
  is this codebase's existing, established home for EditMode tests that need `OneBack.Runtime`
  types — put these two files there instead. They still run under Unity's `TestMode.EditMode`;
  only the folder changes.

**Interfaces:**
- Produces:
  - `struct DialogueLine { string Speaker; string PortraitKey; string Text; DialogueLine(string speaker, string portraitKey, string text); }`
  - `static class MascotDialogueStrings` with the static `DialogueLine` properties listed in Step 3 below — these exact names are what Tasks 5 and 6 call.
  - `sealed class MascotPortraits : ScriptableObject { Sprite Get(string key); internal void SetEntriesForTests(Entry[] entries); struct Entry { string Key; Sprite Sprite; } }`

- [ ] **Step 1: Write `DialogueLine`**

```csharp
using System;

namespace OneBack.Presentation
{
    /// <summary>One dialogue-box beat: who's speaking, which portrait to show, and the line.</summary>
    public readonly struct DialogueLine : IEquatable<DialogueLine>
    {
        public string Speaker { get; }
        public string PortraitKey { get; }
        public string Text { get; }

        public DialogueLine(string speaker, string portraitKey, string text)
        {
            Speaker = speaker ?? throw new ArgumentNullException(nameof(speaker));
            PortraitKey = portraitKey ?? throw new ArgumentNullException(nameof(portraitKey));
            Text = text ?? throw new ArgumentNullException(nameof(text));
        }

        public bool Equals(DialogueLine other) =>
            Speaker == other.Speaker && PortraitKey == other.PortraitKey && Text == other.Text;

        public override bool Equals(object obj) => obj is DialogueLine other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Speaker, PortraitKey, Text);
    }
}
```

- [ ] **Step 2: Write the failing test for `MascotPortraits`**

```csharp
using NUnit.Framework;
using UnityEngine;
using OneBack.Presentation;

public class MascotPortraitsTests
{
    [Test]
    public void Get_ReturnsSpriteRegisteredUnderKey()
    {
        var sprite = Sprite.Create(new Texture2D(1, 1), new Rect(0, 0, 1, 1), Vector2.zero);
        var portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        portraits.SetEntriesForTests(new[] { new MascotPortraits.Entry { Key = "Happy_cat", Sprite = sprite } });

        Assert.AreSame(sprite, portraits.Get("Happy_cat"));
    }

    [Test]
    public void Get_UnknownKey_Throws()
    {
        var portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        portraits.SetEntriesForTests(System.Array.Empty<MascotPortraits.Entry>());

        Assert.Throws<System.ArgumentOutOfRangeException>(() => portraits.Get("Nope_cat"));
    }
}
```

- [ ] **Step 3: Run it, confirm it fails to compile** (type doesn't exist yet) — `tests-run` filtered to `MascotPortraitsTests`.

- [ ] **Step 4: Write `MascotPortraits`**

```csharp
using System;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>Sprite lookup for the tutorial mascot's portrait poses, assigned in the Inspector.</summary>
    [CreateAssetMenu(menuName = "OneBack/Mascot Portraits", fileName = "MascotPortraits")]
    public sealed class MascotPortraits : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string Key;
            public Sprite Sprite;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        public Sprite Get(string key)
        {
            foreach (var entry in _entries)
                if (entry.Key == key) return entry.Sprite;

            throw new ArgumentOutOfRangeException(nameof(key), key,
                "No portrait registered for this key.");
        }

        internal void SetEntriesForTests(Entry[] entries) => _entries = entries;
    }
}
```

- [ ] **Step 5: Run the `MascotPortraits` tests, confirm PASS.**

- [ ] **Step 6: Write `MascotDialogueStrings`** — every line from `docs/practice-tutorial-script.md`'s current confirmed version, verbatim (re-read the doc before copying — it has changed shape several times):

```csharp
namespace OneBack.Presentation
{
    /// <summary>
    /// English-draft dialogue lines for the guided-tutorial mascot. Deliberately separate from
    /// Strings.cs: this copy is not yet localized, so it is not subject to StringsTests'
    /// Thai-glyph/UTF-8/line-width assertions, which test Strings.cs specifically.
    /// </summary>
    public static class MascotDialogueStrings
    {
        public const string Speaker = "Dobby";

        // Guided Tutorial (T-01..T-09)
        public static DialogueLine TutorialGreeting =>
            new DialogueLine(Speaker, "Greeting_cat", "Hiya! I'm Dobby.");

        public static DialogueLine TutorialSelfIntro =>
            new DialogueLine(Speaker, "Talk1_cat",
                "I'm a cat master, who will teach\nyou to play the one-back task game.");

        public static DialogueLine TutorialLeadIn =>
            new DialogueLine(Speaker, "Talk2_cat", "Let's learn with one real example first.");

        public static DialogueLine TutorialFirstCard =>
            new DialogueLine(Speaker, "Spell_cat",
                "Careful — the first card flips face\ndown before I ask. Answer from memory.");

        public static DialogueLine TutorialGap =>
            new DialogueLine(Speaker, "Ball_cat", "...and away it goes.");

        public static DialogueLine TutorialSecondCard =>
            new DialogueLine(Speaker, "Spell_cat",
                "The second card is coming.\nYou need to realize: is it the same?");

        public static DialogueLine TutorialQuestion =>
            new DialogueLine(Speaker, "Question_cat",
                "Tap Yes (ใช่) if they matched, No\n(ไม่ใช่) if not. Nothing's scored yet.");

        public static DialogueLine TutorialCorrect =>
            new DialogueLine(Speaker, "Happy_cat", "That's it — you've got it!");

        public static DialogueLine TutorialWrong =>
            new DialogueLine(Speaker, "Sad_cat",
                "Not quite — let's try that again\nwith a fresh pair.");

        public static DialogueLine TutorialReady =>
            new DialogueLine(Speaker, "Ball_cat", "Ready? Four cards — let's go!");

        // Real practice trials (Q{n}-A..D)
        public static DialogueLine PracticeReference =>
            new DialogueLine(Speaker, "Talk1_cat", "Card 1 — take a good look.");

        public static DialogueLine PracticeBlank =>
            new DialogueLine(Speaker, "Talk2_cat", "...and away it goes.");

        public static DialogueLine PracticeProbe =>
            new DialogueLine(Speaker, "Talk1_cat",
                "Here's the next card.\nCompare it to the one you just saw.");

        public static DialogueLine PracticePrompt =>
            new DialogueLine(Speaker, "Question_cat",
                "Same as before? Yes or No —\nyou've got ten seconds.");

        // Feedback Bank
        public static DialogueLine FeedbackHit =>
            new DialogueLine(Speaker, "Happy_cat", "That's it — well spotted!");

        public static DialogueLine FeedbackMiss =>
            new DialogueLine(Speaker, "Sad_cat",
                "Not quite that time.\nNo worries — look closer next round.");

        public static DialogueLine FeedbackSlow =>
            new DialogueLine(Speaker, "Talk2_cat",
                "Time ran out on that one!\nTry to answer a little quicker.");

        public static DialogueLine FeedbackFast =>
            new DialogueLine(Speaker, "Talk1_cat",
                "Whoa, speedy paws!\nTake a breath and really look first.");

        public static DialogueLine FeedbackSkip =>
            new DialogueLine(Speaker, "Ball_cat",
                "That one got interrupted —\nit doesn't count. Let's move on.");

        // Closing (C-01..C-04)
        public static DialogueLine ClosingPraise =>
            new DialogueLine(Speaker, "Happy_cat", "Nice work — practice done!");

        public static DialogueLine ClosingEncouragement =>
            new DialogueLine(Speaker, "Talk1_cat", "You've got the hang of it now.");

        public static DialogueLine ClosingWhatsNext =>
            new DialogueLine(Speaker, "Talk2_cat",
                "Next up: twenty real cards —\nand this time, your score counts.");

        public static DialogueLine ClosingReady =>
            new DialogueLine(Speaker, "Question_cat", "Ready?");
    }
}
```

- [ ] **Step 7: Write the failing test guarding portrait-key typos**

```csharp
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OneBack.Presentation;

public class MascotDialogueStringsTests
{
    private static readonly string[] ImportedPortraitKeys =
    {
        "Greeting_cat", "Talk1_cat", "Talk2_cat", "Question_cat",
        "Think_cat", "Happy_cat", "Ball_cat", "Sad_cat", "Spell_cat"
    };

    [Test]
    public void EveryLine_UsesAnImportedPortraitKey()
    {
        var lineProperties = typeof(MascotDialogueStrings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DialogueLine));

        foreach (var property in lineProperties)
        {
            var line = (DialogueLine)property.GetValue(null);
            Assert.Contains(line.PortraitKey, ImportedPortraitKeys,
                $"{property.Name} references an unimported portrait key '{line.PortraitKey}'.");
        }
    }

    [Test]
    public void EveryLine_HasNonEmptySpeakerAndText()
    {
        var lineProperties = typeof(MascotDialogueStrings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DialogueLine));

        foreach (var property in lineProperties)
        {
            var line = (DialogueLine)property.GetValue(null);
            Assert.IsNotEmpty(line.Speaker, $"{property.Name} has an empty Speaker.");
            Assert.IsNotEmpty(line.Text, $"{property.Name} has empty Text.");
        }
    }
}
```

- [ ] **Step 8: Run both new EditMode test files, confirm PASS.**

Run: `tests-run` with `testMode=EditMode`, filtered to `MascotPortraitsTests` and `MascotDialogueStringsTests`.

- [ ] **Step 9: Commit**

```bash
git add Assets/Scripts/Presentation/DialogueLine.cs Assets/Scripts/Presentation/DialogueLine.cs.meta \
        Assets/Scripts/Presentation/MascotDialogueStrings.cs Assets/Scripts/Presentation/MascotDialogueStrings.cs.meta \
        Assets/Scripts/Presentation/MascotPortraits.cs Assets/Scripts/Presentation/MascotPortraits.cs.meta \
        Assets/Tests/EditModeScene/MascotPortraitsTests.cs Assets/Tests/EditModeScene/MascotPortraitsTests.cs.meta \
        Assets/Tests/EditModeScene/MascotDialogueStringsTests.cs Assets/Tests/EditModeScene/MascotDialogueStringsTests.cs.meta
git commit -m "feat(dialogue): add DialogueLine, MascotDialogueStrings, MascotPortraits"
```

(`.meta` files are created by Unity on import/compile — if a listed one doesn't exist yet when you stage, drop it from the `git add` list; don't fabricate one by hand.)

---

### Task 3: `DialogueController`

**Files:**
- Create: `Assets/Scripts/Presentation/DialogueController.cs`
- Test: `Assets/Tests/PlayMode/DialogueControllerTests.cs`

**Interfaces:**
- Consumes: `OneBack.Presentation.DialogueLine`, `OneBack.Presentation.MascotPortraits` (Task 2).
- Produces:
  ```csharp
  public sealed class DialogueController
  {
      public void Bind(GameObject box, TMP_Text nameText, Image portraitImage, TMP_Text bodyText,
                        Button advanceButton, GameObject advanceIndicator, MascotPortraits portraits);
      public void Show(DialogueLine line);
      public void Hide();
      public IEnumerator WaitForAdvance();
      public IEnumerator ShowAndWaitForAdvance(DialogueLine line);
      public IEnumerator ShowAndHoldMs(DialogueLine line, int milliseconds, float timeScale);
  }
  ```
  Tasks 5 and 6 call `Show`, `Hide`, `ShowAndWaitForAdvance`, and `ShowAndHoldMs`. Task 8 calls `Bind`.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TMPro;
using OneBack.Presentation;

public class DialogueControllerTests
{
    private GameObject _root;
    private CoroutineHost _host;
    private GameObject _box;
    private TMP_Text _nameText;
    private Image _portraitImage;
    private TMP_Text _bodyText;
    private Button _advanceButton;
    private GameObject _advanceIndicator;
    private MascotPortraits _portraits;
    private DialogueController _controller;

    private sealed class CoroutineHost : MonoBehaviour { }

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("DialogueTestRig");
        _host = _root.AddComponent<CoroutineHost>();

        _box = new GameObject("DialogueBox");
        _box.transform.SetParent(_root.transform);

        var nameGO = new GameObject("NameText");
        nameGO.transform.SetParent(_box.transform);
        _nameText = nameGO.AddComponent<TextMeshProUGUI>();

        var portraitGO = new GameObject("Portrait");
        portraitGO.transform.SetParent(_box.transform);
        _portraitImage = portraitGO.AddComponent<Image>();

        var bodyGO = new GameObject("BodyText");
        bodyGO.transform.SetParent(_box.transform);
        _bodyText = bodyGO.AddComponent<TextMeshProUGUI>();

        var buttonGO = new GameObject("AdvanceButton");
        buttonGO.transform.SetParent(_box.transform);
        buttonGO.AddComponent<Image>();
        _advanceButton = buttonGO.AddComponent<Button>();

        _advanceIndicator = new GameObject("AdvanceIndicator");
        _advanceIndicator.transform.SetParent(_box.transform);

        var sprite = Sprite.Create(new Texture2D(1, 1), new Rect(0, 0, 1, 1), Vector2.zero);
        _portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        _portraits.SetEntriesForTests(new[] { new MascotPortraits.Entry { Key = "Happy_cat", Sprite = sprite } });

        _controller = new DialogueController();
        _controller.Bind(_box, _nameText, _portraitImage, _bodyText, _advanceButton, _advanceIndicator, _portraits);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_root);

    [Test]
    public void Show_SetsTextPortraitAndActivatesBox()
    {
        _controller.Show(new DialogueLine("Dobby", "Happy_cat", "Hi there"));

        Assert.IsTrue(_box.activeSelf);
        Assert.AreEqual("Dobby", _nameText.text);
        Assert.AreEqual("Hi there", _bodyText.text);
        Assert.AreEqual("Happy_cat", _portraitImage.sprite.name == null ? null : _portraits.Get("Happy_cat").name);
    }

    [Test]
    public void Hide_DeactivatesBox()
    {
        _controller.Show(new DialogueLine("Dobby", "Happy_cat", "Hi there"));
        _controller.Hide();

        Assert.IsFalse(_box.activeSelf);
    }

    [UnityTest]
    public IEnumerator WaitForAdvance_BlocksUntilButtonClicked()
    {
        _controller.Show(new DialogueLine("Dobby", "Happy_cat", "Hi there"));
        bool completed = false;
        _host.StartCoroutine(WaitThenFlag());
        yield return null;

        Assert.IsFalse(completed, "should still be waiting before the tap");

        _advanceButton.onClick.Invoke();
        yield return null;

        Assert.IsTrue(completed, "should have advanced after the tap");

        IEnumerator WaitThenFlag()
        {
            yield return _controller.WaitForAdvance();
            completed = true;
        }
    }

    [UnityTest]
    public IEnumerator WaitForAdvance_IgnoresClicksBeforeItStarts()
    {
        _controller.Show(new DialogueLine("Dobby", "Happy_cat", "Hi there"));
        _advanceButton.onClick.Invoke(); // click before anyone is waiting
        bool completed = false;
        _host.StartCoroutine(WaitThenFlag());
        yield return null;

        Assert.IsFalse(completed, "a stale click before WaitForAdvance started must not count");

        IEnumerator WaitThenFlag()
        {
            yield return _controller.WaitForAdvance();
            completed = true;
        }
    }
}
```

- [ ] **Step 2: Run, confirm compile failure** (type doesn't exist).

- [ ] **Step 3: Write `DialogueController`**

```csharp
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// Drives the VN-style dialogue box: shows a line, gates advancement on a tap. Bound to raw
    /// scene references the same way CardView is bound, rather than being a MonoBehaviour itself.
    /// </summary>
    public sealed class DialogueController
    {
        private GameObject _box;
        private TMP_Text _nameText;
        private Image _portraitImage;
        private TMP_Text _bodyText;
        private Button _advanceButton;
        private Image _advanceButtonImage;
        private GameObject _advanceIndicator;
        private MascotPortraits _portraits;

        private bool _advanceReady;
        private bool _advanceRequested;

        public void Bind(GameObject box, TMP_Text nameText, Image portraitImage, TMP_Text bodyText,
                          Button advanceButton, GameObject advanceIndicator, MascotPortraits portraits)
        {
            _box = box ?? throw new ArgumentNullException(nameof(box));
            _nameText = nameText ?? throw new ArgumentNullException(nameof(nameText));
            _portraitImage = portraitImage ?? throw new ArgumentNullException(nameof(portraitImage));
            _bodyText = bodyText ?? throw new ArgumentNullException(nameof(bodyText));
            _advanceButton = advanceButton ?? throw new ArgumentNullException(nameof(advanceButton));
            _advanceIndicator = advanceIndicator ?? throw new ArgumentNullException(nameof(advanceIndicator));
            _portraits = portraits ?? throw new ArgumentNullException(nameof(portraits));

            _advanceButton.onClick.AddListener(RequestAdvance);
            _advanceButtonImage = _advanceButton.GetComponent<Image>();
            _advanceIndicator.SetActive(false);
            _box.SetActive(false);

            // The advance button covers the whole dialogue box, which sits over the same screen
            // region as the real Yes/No response panel during a trial's prompt phase (discovered
            // in Task 7's review, when the box was actually placed in the real scene). Its raycast
            // must stay off outside WaitForAdvance() so it never intercepts taps meant for the
            // real answer buttons underneath it.
            SetAdvanceButtonRaycasting(false);
        }

        public void Show(DialogueLine line)
        {
            _box.SetActive(true);
            _nameText.text = line.Speaker;
            _bodyText.text = line.Text;
            _portraitImage.sprite = _portraits.Get(line.PortraitKey);
        }

        public void Hide() => _box.SetActive(false);

        private void RequestAdvance()
        {
            if (_advanceReady) _advanceRequested = true;
        }

        public IEnumerator WaitForAdvance()
        {
            _advanceRequested = false;
            _advanceReady = true;
            _advanceIndicator.SetActive(true);
            SetAdvanceButtonRaycasting(true);

            while (!_advanceRequested) yield return null;

            _advanceReady = false;
            _advanceIndicator.SetActive(false);
            SetAdvanceButtonRaycasting(false);
        }

        private void SetAdvanceButtonRaycasting(bool enabled)
        {
            if (_advanceButtonImage != null) _advanceButtonImage.raycastTarget = enabled;
        }

        public IEnumerator ShowAndWaitForAdvance(DialogueLine line)
        {
            Show(line);
            yield return WaitForAdvance();
        }

        public IEnumerator ShowAndHoldMs(DialogueLine line, int milliseconds, float timeScale)
        {
            Show(line);
            yield return new WaitForSecondsRealtime(milliseconds / 1000f * timeScale);
        }
    }
}
```

- [ ] **Step 4: Run tests, confirm PASS.**

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Presentation/DialogueController.cs Assets/Scripts/Presentation/DialogueController.cs.meta \
        Assets/Tests/PlayMode/DialogueControllerTests.cs Assets/Tests/PlayMode/DialogueControllerTests.cs.meta
git commit -m "feat(dialogue): add DialogueController with tap-gated advance"
```

---

### Task 4: Add Dialogue fields to `ScreenRefs`

**Files:**
- Modify: `Assets/Scripts/Presentation/ScreenRefs.cs`

**Interfaces:**
- Produces: new public fields `DialogueBox:GameObject`, `DialogueNameText:TMP_Text`, `DialoguePortraitImage:Image`, `DialogueBodyText:TMP_Text`, `DialogueAdvanceButton:Button`, `DialogueAdvanceIndicator:GameObject`, `Portraits:MascotPortraits` — Task 7 wires these in the saved scene, Task 8 passes them into `DialogueController.Bind(...)`.

- [ ] **Step 1: Read the current file to find the existing `[Header("Assets")]` block** (it currently ends with the `Catalog:CardCatalog` field, per the codebase's `ScreenRefs.cs`) and confirm exact using-directives already present (`TMPro`, `UnityEngine.UI`).

- [ ] **Step 2: Add the new header block**, immediately after the existing `[Header("Assets")]` field(s), before the closing brace of the class:

```csharp
    [Header("Dialogue")]
    public GameObject DialogueBox;
    public TMP_Text DialogueNameText;
    public Image DialoguePortraitImage;
    public TMP_Text DialogueBodyText;
    public Button DialogueAdvanceButton;
    public GameObject DialogueAdvanceIndicator;
    public MascotPortraits Portraits;
```

- [ ] **Step 3: Run the existing `MainGameSceneTests` (or equivalent reflection-walking scene test named in the class's doc comment)** — expect it to now FAIL, since the saved scene doesn't wire these fields yet. This failure is expected and will be resolved by Task 7; record the failing test name to re-check after Task 7.

- [ ] **Step 4: Run the full EditMode suite** to confirm nothing else broke from the field addition (`tests-run`, `testMode=EditMode`).

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Presentation/ScreenRefs.cs
git commit -m "feat(dialogue): add dialogue box fields to ScreenRefs"
```

---

### Task 5: `GuidedTutorialRunner`

**Files:**
- Create: `Assets/Scripts/Session/GuidedTutorialRunner.cs`
- Test: `Assets/Tests/PlayMode/GuidedTutorialRunnerTests.cs`

**Interfaces:**
- Consumes: `OneBack.Presentation.DialogueController` (Task 3), `OneBack.Presentation.MascotDialogueStrings` (Task 2), `CardView` (existing, `ShowCard(int)`/`ShowBack()`), `PressOnsetTarget` (existing, `event Action<PressOnsetTarget> Pressed`), `CanvasGroup` (existing `ResponsePanel`), `OneBack.Core.Answer` (existing enum: `Yes`, `No`, `None`).
- Produces:
  ```csharp
  public sealed class GuidedTutorialRunner
  {
      public GuidedTutorialRunner(DialogueController dialogue, CardView cardView, int deckSize,
          PressOnsetTarget yesPress, PressOnsetTarget noPress, CanvasGroup responsePanel,
          Func<int, int> nextInt);
      public float TimeScale { get; set; } // default 1f
      public IEnumerator Run();
  }
  ```
  Task 8 constructs this once and calls `Run()` before the practice block starts.

- [ ] **Step 1: Write the failing tests.** These reuse the exact `CardView`/`CardCatalog` construction from `Assets/Tests/PlayMode/TrialRunnerTests.cs`'s `[SetUp]` method — **read that method first and copy its `CardView`/`CardCatalog`/`Card Image` setup verbatim** into this test class's `[SetUp]`, then add the dialogue-box and Yes/No rig on top of it (same `Yes`/`No` GameObject-with-`Image`+`Button`+`PressOnsetTarget` pattern that file already uses for `YesPress`/`NoPress`, plus a `ResponsePanel` `CanvasGroup`, plus the `DialogueController` rig from Task 3's test `[SetUp]`).

```csharp
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;

public class GuidedTutorialRunnerTests
{
    private GameObject _root;
    private CoroutineHost _host;
    // ... CardView/CardCatalog/CardImage fields, copied from TrialRunnerTests.SetUp ...
    private CardView _cardView;
    private PressOnsetTarget _yesPress;
    private PressOnsetTarget _noPress;
    private CanvasGroup _responsePanel;
    private DialogueController _dialogue;
    private GameObject _dialogueBox;
    private Button _advanceButton;

    private sealed class CoroutineHost : MonoBehaviour { }

    [SetUp]
    public void SetUp()
    {
        // TODO(implementer): paste TrialRunnerTests.SetUp's CardView/CardCatalog/Card Image
        // construction here verbatim, assigning to _cardView. Then:

        _root = new GameObject("TutorialTestRig"); // adjust if TrialRunnerTests.SetUp already makes a root
        _host = _root.AddComponent<CoroutineHost>();

        var panelGO = new GameObject("Panel");
        panelGO.transform.SetParent(_root.transform);
        _responsePanel = panelGO.AddComponent<CanvasGroup>();

        var yesGO = new GameObject("Yes");
        yesGO.transform.SetParent(panelGO.transform);
        yesGO.AddComponent<Image>();
        yesGO.AddComponent<Button>();
        _yesPress = yesGO.AddComponent<PressOnsetTarget>();

        var noGO = new GameObject("No");
        noGO.transform.SetParent(panelGO.transform);
        noGO.AddComponent<Image>();
        noGO.AddComponent<Button>();
        _noPress = noGO.AddComponent<PressOnsetTarget>();

        // Dialogue rig — same construction as DialogueControllerTests.SetUp.
        _dialogueBox = new GameObject("DialogueBox");
        _dialogueBox.transform.SetParent(_root.transform);
        var nameGO = new GameObject("NameText");
        nameGO.transform.SetParent(_dialogueBox.transform);
        var nameText = nameGO.AddComponent<TMPro.TextMeshProUGUI>();
        var portraitGO = new GameObject("Portrait");
        portraitGO.transform.SetParent(_dialogueBox.transform);
        var portraitImage = portraitGO.AddComponent<Image>();
        var bodyGO = new GameObject("BodyText");
        bodyGO.transform.SetParent(_dialogueBox.transform);
        var bodyText = bodyGO.AddComponent<TMPro.TextMeshProUGUI>();
        var buttonGO = new GameObject("AdvanceButton");
        buttonGO.transform.SetParent(_dialogueBox.transform);
        buttonGO.AddComponent<Image>();
        _advanceButton = buttonGO.AddComponent<Button>();
        var indicator = new GameObject("AdvanceIndicator");
        indicator.transform.SetParent(_dialogueBox.transform);

        var sprite = Sprite.Create(new Texture2D(1, 1), new Rect(0, 0, 1, 1), Vector2.zero);
        var portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        portraits.SetEntriesForTests(new[]
        {
            new MascotPortraits.Entry { Key = "Greeting_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Talk1_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Talk2_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Spell_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Ball_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Question_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Happy_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Sad_cat", Sprite = sprite },
        });

        _dialogue = new DialogueController();
        _dialogue.Bind(_dialogueBox, nameText, portraitImage, bodyText, _advanceButton, indicator, portraits);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_root);

    private void Tap() => _advanceButton.onClick.Invoke();

    [UnityTest]
    public IEnumerator Run_CorrectFirstAnswer_CompletesAndHidesDialogue()
    {
        // Sequence: reference=3, isMatch-coin=0 (match) -> probe==reference, correct answer is Yes.
        var draws = new Queue<int>(new[] { 3, 0 });
        var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
            _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n);
        runner.TimeScale = 0.001f;

        bool completed = false;
        _host.StartCoroutine(RunThenFlag());
        yield return null;

        Tap(); yield return null; // greeting
        Tap(); yield return null; // self-intro
        Tap(); yield return null; // lead-in
        Tap(); yield return null; // first card
        yield return new WaitForSecondsRealtime(0.05f); // 2000ms * 0.001 scale, plus margin
        Tap(); yield return null; // second card

        _yesPress.RaisePressedForTests(); // answering Yes when isMatch=true is correct
        yield return null;

        Tap(); yield return null; // "That's it — you've got it!"
        Tap(); yield return null; // "Ready? Four cards — let's go!"
        yield return null;

        Assert.IsTrue(completed);
        Assert.IsFalse(_dialogueBox.activeSelf, "dialogue box should hide once the tutorial completes");

        IEnumerator RunThenFlag()
        {
            yield return runner.Run();
            completed = true;
        }
    }

    [UnityTest]
    public IEnumerator Run_WrongAnswerRedrawsFreshPairThenSucceeds()
    {
        // First pass: reference=1, coin=1 (mismatch) -> answering Yes is WRONG.
        // Retry pass: reference=5, coin=0 (match) -> answering Yes is correct.
        var draws = new Queue<int>(new[] { 1, 1, 5, 0 });
        var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
            _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n);
        runner.TimeScale = 0.001f;

        bool completed = false;
        _host.StartCoroutine(RunThenFlag());
        yield return null;

        Tap(); yield return null; // greeting
        Tap(); yield return null; // self-intro
        Tap(); yield return null; // lead-in
        Tap(); yield return null; // first card (attempt 1)
        yield return new WaitForSecondsRealtime(0.05f);
        Tap(); yield return null; // second card (attempt 1)

        _yesPress.RaisePressedForTests(); // wrong: mismatch pair, correct answer was No
        yield return null;

        Tap(); yield return null; // "Not quite — let's try that again..."
        Tap(); yield return null; // first card (attempt 2, fresh pair)
        yield return new WaitForSecondsRealtime(0.05f);
        Tap(); yield return null; // second card (attempt 2)

        _yesPress.RaisePressedForTests(); // correct this time: match pair
        yield return null;

        Tap(); yield return null; // "That's it — you've got it!"
        Tap(); yield return null; // "Ready? Four cards — let's go!"
        yield return null;

        Assert.IsTrue(completed, "should eventually complete after a redraw");
        Assert.AreEqual(0, draws.Count, "should have drawn exactly 4 random values across both attempts");

        IEnumerator RunThenFlag()
        {
            yield return runner.Run();
            completed = true;
        }
    }
}
```

`PressOnsetTarget.RaisePressedForTests()` is a small **new** internal test-only method to add to the existing `PressOnsetTarget.cs` in this same step, matching the `...ForTests` convention already used elsewhere in the codebase (e.g. `SessionController.AdvanceFromGateForTests`):

```csharp
// In Assets/Scripts/Presentation/PressOnsetTarget.cs, alongside the existing Pressed event:
internal void RaisePressedForTests() => Pressed?.Invoke(this);
```

Also add `using System.Collections.Generic;` to the test file for `Queue<int>`.

- [ ] **Step 2: Run, confirm compile failure** (`GuidedTutorialRunner` doesn't exist; `RaisePressedForTests` doesn't exist).

- [ ] **Step 3: Add `RaisePressedForTests` to `PressOnsetTarget.cs`** as shown above.

- [ ] **Step 4: Write `GuidedTutorialRunner`**

```csharp
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using OneBack.Core;
using OneBack.Presentation;

namespace OneBack.Session
{
    /// <summary>
    /// The single interactive walkthrough (script T-01..T-09): teaches the one-back mechanic with
    /// its own demo card pair, retrying with a fresh pair on a wrong answer, before the real
    /// 4-trial Practice block begins. Never touches SequenceGenerator or the real deck/answer key.
    /// </summary>
    public sealed class GuidedTutorialRunner
    {
        private readonly DialogueController _dialogue;
        private readonly CardView _cardView;
        private readonly int _deckSize;
        private readonly PressOnsetTarget _yesPress;
        private readonly PressOnsetTarget _noPress;
        private readonly CanvasGroup _responsePanel;
        private readonly Func<int, int> _nextInt;

        public float TimeScale { get; set; } = 1f;

        public GuidedTutorialRunner(DialogueController dialogue, CardView cardView, int deckSize,
            PressOnsetTarget yesPress, PressOnsetTarget noPress, CanvasGroup responsePanel,
            Func<int, int> nextInt)
        {
            _dialogue = dialogue ?? throw new ArgumentNullException(nameof(dialogue));
            _cardView = cardView ?? throw new ArgumentNullException(nameof(cardView));
            if (deckSize < 2) throw new ArgumentOutOfRangeException(nameof(deckSize), deckSize,
                "Need at least 2 cards to draw a demo pair.");
            _deckSize = deckSize;
            _yesPress = yesPress ?? throw new ArgumentNullException(nameof(yesPress));
            _noPress = noPress ?? throw new ArgumentNullException(nameof(noPress));
            _responsePanel = responsePanel ?? throw new ArgumentNullException(nameof(responsePanel));
            _nextInt = nextInt ?? throw new ArgumentNullException(nameof(nextInt));
        }

        public IEnumerator Run()
        {
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialGreeting);
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialSelfIntro);
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialLeadIn);

            while (true)
            {
                var (referenceIndex, probeIndex, isMatch) = DrawDemoPair();

                _cardView.ShowCard(referenceIndex);
                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialFirstCard);

                _cardView.ShowBack();
                yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.TutorialGap, 2000, TimeScale);

                _cardView.ShowCard(probeIndex);
                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialSecondCard);

                _cardView.ShowBack();
                OpenResponsePanel();
                _dialogue.Show(MascotDialogueStrings.TutorialQuestion);

                Answer answer = Answer.None;
                yield return WaitForAnswer(a => answer = a);
                CloseResponsePanel();

                bool correct = (answer == Answer.Yes) == isMatch;
                if (correct)
                {
                    yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialCorrect);
                    break;
                }

                yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialWrong);
            }

            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.TutorialReady);
            _dialogue.Hide();
        }

        private (int reference, int probe, bool isMatch) DrawDemoPair()
        {
            int reference = _nextInt(_deckSize);
            bool isMatch = _nextInt(2) == 0;
            int probe = isMatch ? reference : DrawDifferentIndex(reference);
            return (reference, probe, isMatch);
        }

        private int DrawDifferentIndex(int exclude)
        {
            int candidate;
            do { candidate = _nextInt(_deckSize); } while (candidate == exclude);
            return candidate;
        }

        private IEnumerator WaitForAnswer(Action<Answer> onAnswer)
        {
            Answer result = Answer.None;
            void OnYes(PressOnsetTarget _) => result = Answer.Yes;
            void OnNo(PressOnsetTarget _) => result = Answer.No;

            _yesPress.Pressed += OnYes;
            _noPress.Pressed += OnNo;

            while (result == Answer.None) yield return null;

            _yesPress.Pressed -= OnYes;
            _noPress.Pressed -= OnNo;
            onAnswer(result);
        }

        private void OpenResponsePanel()
        {
            _responsePanel.alpha = 1f;
            _responsePanel.interactable = true;
            _responsePanel.blocksRaycasts = true;
        }

        private void CloseResponsePanel()
        {
            _responsePanel.alpha = 0f;
            _responsePanel.interactable = false;
            _responsePanel.blocksRaycasts = false;
        }
    }
}
```

- [ ] **Step 5: Run the tests.** If the `TrialRunnerTests.SetUp` copy-paste for `_cardView` needs adjusting (exact field/method names differ from what's assumed above), fix the test rig to match the real `CardView`/`CardCatalog` API — do not change `GuidedTutorialRunner`'s production code to work around a test-rig mismatch. Confirm PASS.

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Session/GuidedTutorialRunner.cs Assets/Scripts/Session/GuidedTutorialRunner.cs.meta \
        Assets/Scripts/Presentation/PressOnsetTarget.cs \
        Assets/Tests/PlayMode/GuidedTutorialRunnerTests.cs Assets/Tests/PlayMode/GuidedTutorialRunnerTests.cs.meta
git commit -m "feat(dialogue): add GuidedTutorialRunner with retry-on-wrong-answer loop"
```

---

### Task 6: `PracticeNarrator`

**Files:**
- Create: `Assets/Scripts/Session/PracticeNarrator.cs`
- Test: `Assets/Tests/PlayMode/PracticeNarratorTests.cs`

**Interfaces:**
- Consumes: `OneBack.Presentation.DialogueController` (Task 3), `OneBack.Presentation.MascotDialogueStrings` (Task 2), `OneBack.Core.TierConfig` (existing: `ReferenceMs`, `BlankMs`, `ProbeMs`, `FeedbackMs`), `OneBack.Core.TrialOutcome` (existing enum: `Hit`, `Miss`, `FalseAlarm`, `CorrectRejection`, `Omission`, `Anticipation`, `Invalidated`).
- Produces:
  ```csharp
  public sealed class PracticeNarrator
  {
      public PracticeNarrator(DialogueController dialogue);
      public IEnumerator NarrateReferenceThroughPrompt(TierConfig cfg, float timeScale);
      public IEnumerator ShowFeedback(TrialOutcome outcome, TierConfig cfg, float timeScale);
  }
  ```
  Task 8 starts `NarrateReferenceThroughPrompt` via `StartCoroutine` alongside each real practice trial, stops it once the trial completes, then yields `ShowFeedback` with the trial's actual outcome.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;

public class PracticeNarratorTests
{
    private GameObject _root;
    private TMPro.TMP_Text _nameText;
    private Image _portraitImage;
    private TMPro.TMP_Text _bodyText;
    private DialogueController _dialogue;
    private PracticeNarrator _narrator;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("NarratorTestRig");
        var box = new GameObject("DialogueBox");
        box.transform.SetParent(_root.transform);
        var nameGO = new GameObject("NameText");
        nameGO.transform.SetParent(box.transform);
        _nameText = nameGO.AddComponent<TMPro.TextMeshProUGUI>();
        var portraitGO = new GameObject("Portrait");
        portraitGO.transform.SetParent(box.transform);
        _portraitImage = portraitGO.AddComponent<Image>();
        var bodyGO = new GameObject("BodyText");
        bodyGO.transform.SetParent(box.transform);
        _bodyText = bodyGO.AddComponent<TMPro.TextMeshProUGUI>();
        var buttonGO = new GameObject("AdvanceButton");
        buttonGO.transform.SetParent(box.transform);
        buttonGO.AddComponent<Image>();
        var advanceButton = buttonGO.AddComponent<Button>();
        var indicator = new GameObject("AdvanceIndicator");
        indicator.transform.SetParent(box.transform);

        var sprite = Sprite.Create(new Texture2D(1, 1), new Rect(0, 0, 1, 1), Vector2.zero);
        var portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        portraits.SetEntriesForTests(new[]
        {
            new MascotPortraits.Entry { Key = "Talk1_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Talk2_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Question_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Happy_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Sad_cat", Sprite = sprite },
            new MascotPortraits.Entry { Key = "Ball_cat", Sprite = sprite },
        });

        _dialogue = new DialogueController();
        _dialogue.Bind(box, _nameText, _portraitImage, _bodyText, advanceButton, indicator, portraits);
        _narrator = new PracticeNarrator(_dialogue);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_root);

    [UnityTest]
    public IEnumerator NarrateReferenceThroughPrompt_ShowsLinesInOrder()
    {
        // NarrateReferenceThroughPrompt yields nested IEnumerators (each a
        // DialogueController.ShowAndHoldMs call). Unity's test runner flattens nested
        // yields automatically when IT drives the outer [UnityTest] method, but a raw
        // routine.MoveNext() called directly by test code does NOT — it only advances
        // the outer generator to the point where it yields the inner enumerator object,
        // without running any of the inner enumerator's code. AdvanceOneBeat below drives
        // both levels by hand so Show() has actually run before each assertion.
        var cfg = TierConfig.ForTier(1);
        var routine = _narrator.NarrateReferenceThroughPrompt(cfg, timeScale: 0.0002f);

        AdvanceOneBeat(routine);
        Assert.AreEqual("Card 1 — take a good look.", _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.ReferenceMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual("...and away it goes.", _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.BlankMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual("Here's the next card.\nCompare it to the one you just saw.", _bodyText.text);

        // The 4th line (PracticePrompt) is a direct, un-wrapped _dialogue.Show(...) call
        // in NarrateReferenceThroughPrompt (no nested ShowAndHoldMs) — a plain MoveNext()
        // on the outer routine runs it synchronously, no inner pump needed.
        yield return new WaitForSecondsRealtime(cfg.ProbeMs / 1000f * 0.0002f + 0.02f);
        routine.MoveNext();
        Assert.AreEqual("Same as before? Yes or No —\nyou've got ten seconds.", _bodyText.text);
    }

    private static void AdvanceOneBeat(IEnumerator routine)
    {
        routine.MoveNext();
        (routine.Current as IEnumerator)?.MoveNext();
    }

    [UnityTest]
    public IEnumerator ShowFeedback_MapsEachOutcomeToExpectedLine()
    {
        // An earlier revision of this plan used [TestCase(...)] x7 on this method. That
        // does NOT work in this project's Unity Test Framework (1.7.0): even with
        // [UnityTest] present, NUnit's TestCaseAttribute builder still rejects the method
        // ("Method has non-void return value, but no result is expected") for every
        // parameterization — [UnityTest] and multiple [TestCase] attributes don't compose
        // on the same method in this version. Looping over the cases inside a single
        // [UnityTest] sidesteps the incompatibility entirely and is the standard pattern
        // for a parameterized coroutine test here.
        var cfg = TierConfig.ForTier(1);
        var cases = new (TrialOutcome outcome, string expectedText)[]
        {
            (TrialOutcome.Hit, "That's it — well spotted!"),
            (TrialOutcome.CorrectRejection, "That's it — well spotted!"),
            (TrialOutcome.Miss, "Not quite that time.\nNo worries — look closer next round."),
            (TrialOutcome.FalseAlarm, "Not quite that time.\nNo worries — look closer next round."),
            (TrialOutcome.Omission, "Time ran out on that one!\nTry to answer a little quicker."),
            (TrialOutcome.Anticipation, "Whoa, speedy paws!\nTake a breath and really look first."),
            (TrialOutcome.Invalidated, "That one got interrupted —\nit doesn't count. Let's move on."),
        };

        foreach (var (outcome, expectedText) in cases)
        {
            yield return _narrator.ShowFeedback(outcome, cfg, timeScale: 0.0002f);
            Assert.AreEqual(expectedText, _bodyText.text, $"outcome={outcome}");
        }
    }
}
```

- [ ] **Step 2: Run, confirm compile failure.**

- [ ] **Step 3: Write `PracticeNarrator`**

```csharp
using System;
using System.Collections;
using OneBack.Core;
using OneBack.Presentation;

namespace OneBack.Session
{
    /// <summary>
    /// Dialogue narration that runs alongside the 4 real (unscored) Practice trials — timed off the
    /// same TierConfig values TrialRunner uses, but entirely independent of it: TrialRunner is never
    /// modified or observed directly. Best-effort visual sync, not frame-locked.
    /// </summary>
    public sealed class PracticeNarrator
    {
        private readonly DialogueController _dialogue;

        public PracticeNarrator(DialogueController dialogue)
        {
            _dialogue = dialogue ?? throw new ArgumentNullException(nameof(dialogue));
        }

        public IEnumerator NarrateReferenceThroughPrompt(TierConfig cfg, float timeScale)
        {
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeReference, cfg.ReferenceMs, timeScale);
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeBlank, cfg.BlankMs, timeScale);
            yield return _dialogue.ShowAndHoldMs(MascotDialogueStrings.PracticeProbe, cfg.ProbeMs, timeScale);

            _dialogue.Show(MascotDialogueStrings.PracticePrompt);
            // Holds here indefinitely — the caller (SessionController) stops this coroutine once
            // the real trial actually completes, since real response time varies per player.
        }

        public IEnumerator ShowFeedback(TrialOutcome outcome, TierConfig cfg, float timeScale)
        {
            yield return _dialogue.ShowAndHoldMs(FeedbackLine(outcome), cfg.FeedbackMs, timeScale);
        }

        private static DialogueLine FeedbackLine(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return MascotDialogueStrings.FeedbackHit;
                case TrialOutcome.Miss:
                case TrialOutcome.FalseAlarm:
                    return MascotDialogueStrings.FeedbackMiss;
                case TrialOutcome.Omission:
                    return MascotDialogueStrings.FeedbackSlow;
                case TrialOutcome.Anticipation:
                    return MascotDialogueStrings.FeedbackFast;
                case TrialOutcome.Invalidated:
                    return MascotDialogueStrings.FeedbackSkip;
                default:
                    throw new ArgumentOutOfRangeException(nameof(outcome), outcome,
                        "Unmapped TrialOutcome for practice narration.");
            }
        }
    }
}
```

- [ ] **Step 4: Run tests, confirm PASS.**

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Session/PracticeNarrator.cs Assets/Scripts/Session/PracticeNarrator.cs.meta \
        Assets/Tests/PlayMode/PracticeNarratorTests.cs Assets/Tests/PlayMode/PracticeNarratorTests.cs.meta
git commit -m "feat(dialogue): add PracticeNarrator for the 4 real practice trials"
```

---

### Task 7: Wire the dialogue box into `MainGame.unity`

**Files:**
- Modify: `Assets/Scenes/MainGame.unity` (via Unity Editor MCP tools, not hand-edited YAML)
- Create: a `MascotPortraits` asset instance (e.g. `Assets/Resources/Mascot/MascotPortraits.asset`)

**Interfaces:**
- Consumes: `ScreenRefs`'s new fields (Task 4), the imported sprites (Task 1).
- Produces: a populated `DialogueBox` hierarchy under the `TrialScreen` GameObject in `MainGame.unity`, with every new `ScreenRefs` field non-null.

- [ ] **Step 1: Open the scene**

Use `scene-open` on `Assets/Scenes/MainGame.unity` (Single mode).

- [ ] **Step 2: Create the `MascotPortraits` asset**

Use `assets-create-folder` if `Assets/Resources/Mascot` needs a `.meta`-tracked folder entry (it likely already exists from Task 1's import). Create a `MascotPortraits` asset via the Unity `Assets > Create > OneBack > Mascot Portraits` menu equivalent — if no direct "create ScriptableObject instance" MCP tool exists, use `script-execute` to run:

```csharp
var asset = ScriptableObject.CreateInstance<OneBack.Presentation.MascotPortraits>();
var entries = new System.Collections.Generic.List<OneBack.Presentation.MascotPortraits.Entry>();
foreach (var key in new[] { "Greeting_cat", "Talk1_cat", "Talk2_cat", "Question_cat", "Think_cat",
                             "Happy_cat", "Ball_cat", "Sad_cat", "Spell_cat" })
{
    var sprite = Resources.Load<Sprite>($"Mascot/{key}");
    entries.Add(new OneBack.Presentation.MascotPortraits.Entry { Key = key, Sprite = sprite });
}
asset.SetEntriesForTests(entries.ToArray()); // internal, but script-execute runs in-editor context
UnityEditor.AssetDatabase.CreateAsset(asset, "Assets/Resources/Mascot/MascotPortraits.asset");
UnityEditor.AssetDatabase.SaveAssets();
```

(`SetEntriesForTests` is `internal`, callable from an in-editor script in the same assembly — if `script-execute` runs outside that assembly boundary, add a small non-test `public void SetEntries(Entry[] entries)` overload to `MascotPortraits` instead, and prefer that from this step; keep `SetEntriesForTests` for the unit tests either way.)

- [ ] **Step 3: Find the `TrialScreen` GameObject and the existing `ScreenRefs` component instance**

Use `gameobject-find` for a GameObject matching `TrialScreen` (per `ScreenRefs.Screens`), and `gameobject-find`/`editor-selection-get` to locate whichever GameObject in the scene holds the `ScreenRefs` component (likely on a `SessionController`-holding root object — check via `gameobject-component-get` if unsure).

- [ ] **Step 4: Build the DialogueBox hierarchy** under `TrialScreen`, matching the Persona-4 reference layout (portrait anchored right, dialogue box across the bottom, name-plate tab top-left of the box, advance indicator bottom-right):

Use `gameobject-create` + `gameobject-component-add` to build, all parented under `TrialScreen`:
- `DialogueBox` (empty `GameObject`, will hold a background `Image`, anchored to the bottom stretch of the screen, e.g. anchor min `(0, 0)` max `(1, 0.28)`)
  - `NamePlate` (`Image` + child `Text (TMP)`, anchored top-left of `DialogueBox`, overlapping its top edge)
  - `Portrait` (`Image`, anchored to the right edge, sized to overlap the top of `DialogueBox` — e.g. anchor `(0.68, 0.15)` to `(1, 1.6)` relative to `DialogueBox` so it extends above the box)
  - `BodyText` (`Text (TMP)`, filling the remaining left/center area of `DialogueBox`)
  - `AdvanceButton` (`Image` + `Button`, invisible/transparent, stretched to cover all of `DialogueBox` so a tap anywhere on the box advances — matches the "Advance on tap" trigger notes throughout the script)
  - `AdvanceIndicator` (small `Image`, e.g. a chevron/arrow sprite if one exists under `Assets/Resources/UI/`, otherwise a plain colored `Image` placeholder, anchored bottom-right of `DialogueBox`)

Use `gameobject-component-modify` / `object-modify` to set each `RectTransform`'s anchors/position per the above, and to set `BodyText`/`NamePlate` text components' font asset to the same `Sarabun SDF` used elsewhere (`Assets/Resources/Fonts/Sarabun SDF.asset`) for visual consistency, even though this feature's copy is English for now.

- [ ] **Step 5: Wire the `ScreenRefs` component's new fields**

Use `gameobject-component-modify` on the GameObject holding `ScreenRefs`, setting:
- `DialogueBox` → the `DialogueBox` GameObject
- `DialogueNameText` → `NamePlate`'s `Text (TMP)` child
- `DialoguePortraitImage` → `Portrait`'s `Image`
- `DialogueBodyText` → `BodyText`'s `Text (TMP)`
- `DialogueAdvanceButton` → `AdvanceButton`'s `Button`
- `DialogueAdvanceIndicator` → `AdvanceIndicator`
- `Portraits` → the `MascotPortraits.asset` created in Step 2

- [ ] **Step 6: Save the scene**

Use `scene-save`.

- [ ] **Step 7: Re-run `MainGameSceneTests`** (the reflection-walking test flagged as expected-to-fail in Task 4, Step 3). Confirm it now PASSes — every `ScreenRefs` field, old and new, is non-null in the saved scene.

- [ ] **Step 8: Capture a screenshot for a sanity check**

Use `editor-application-set-state` to enter Play mode (or `screenshot-scene-view` in edit mode) and `screenshot-game-view` to visually confirm the box roughly matches the reference layout (portrait overlapping top-right, box across bottom, name plate top-left tab, advance indicator bottom-right). Adjust anchors/sizes and re-save if it looks wrong — exact pixel values aren't pinned by any test, so iterate visually here.

- [ ] **Step 9: Commit**

```bash
git add Assets/Scenes/MainGame.unity Assets/Resources/Mascot/MascotPortraits.asset Assets/Resources/Mascot/MascotPortraits.asset.meta
git commit -m "feat(dialogue): wire dialogue box UI into MainGame scene"
```

---

### Task 8: Wire everything into `SessionController`

**Files:**
- Modify: `Assets/Scripts/Session/SessionController.cs`

**Interfaces:**
- Consumes: `DialogueController` (Task 3), `GuidedTutorialRunner` (Task 5), `PracticeNarrator` (Task 6), `ScreenRefs`'s new fields (Task 4), `MascotDialogueStrings` (Task 2, for the Closing lines).

- [ ] **Step 1: Locate the exact insertion points** by searching the real file (not the excerpts in this plan) for these anchor strings, since exact line numbers will have drifted:
  - The `Phase` enum and any existing private fields near it (for adding `_dialogue`, `_tutorial`, `_narrator`, `_rng`).
  - Wherever `Runner` (the `TrialRunner` instance) and `CardView` are currently constructed/bound — add construction of `_dialogue`, `_tutorial`, `_narrator` right there, since they need the same `_refs`/`CardView` references.
  - The line `yield return WaitForGate();` that currently precedes `yield return RunBlock(practice: true);` in `RunSession()`.
  - The line `if (practice && result != null)` inside `RunBlock` (the existing practice-coaching block).
  - The line `yield return RunBlock(practice: true);` itself, to find where it returns control before `CurrentPhase = Phase.Ready;`.

- [ ] **Step 2: Add fields and construction**

Near wherever `CardView` is currently instantiated/bound (same lifecycle point — likely inside whatever method builds the runner, e.g. `BuildRunner()`), add:

```csharp
private DialogueController _dialogue;
private GuidedTutorialRunner _tutorial;
private PracticeNarrator _narrator;
private readonly System.Random _rng = new System.Random();
```

```csharp
_dialogue = new DialogueController();
_dialogue.Bind(_refs.DialogueBox, _refs.DialogueNameText, _refs.DialoguePortraitImage,
    _refs.DialogueBodyText, _refs.DialogueAdvanceButton, _refs.DialogueAdvanceIndicator, _refs.Portraits);

_tutorial = new GuidedTutorialRunner(_dialogue, /* the existing CardView instance */, _context.Config.DeckSize,
    _refs.YesPress, _refs.NoPress, _refs.ResponsePanel, _rng.Next);

_narrator = new PracticeNarrator(_dialogue);
```

(Replace `/* the existing CardView instance */` with whatever field currently holds it — confirm the exact field name from Step 1's search rather than guessing.)

- [ ] **Step 3: Run the Guided Tutorial before the practice block**

Immediately after the `yield return WaitForGate();` that precedes `yield return RunBlock(practice: true);`, insert:

```csharp
_refs.Show(_refs.TrialScreen);
yield return _tutorial.Run();
```

- [ ] **Step 4: Narrate each real practice trial, without touching the existing coaching block**

Inside `RunBlock`, find where `Runner.Run(schedule.Trials[i], r => result = r)` is invoked (however it's currently yielded — nested `yield return` or `yield return StartCoroutine(...)`). Wrap it:

```csharp
Coroutine narration = null;
if (practice)
    narration = StartCoroutine(_narrator.NarrateReferenceThroughPrompt(_context.Config, _timeScale));

yield return Runner.Run(schedule.Trials[i], r => result = r);

if (narration != null) StopCoroutine(narration);
```

Then, immediately **after** the existing practice-coaching block (the `if (practice && result != null) { ... }` that sets `_refs.FeedbackText.text = Strings.PracticeCoaching(...)` — leave that block's own code completely untouched), add:

```csharp
if (practice && result != null)
{
    yield return _narrator.ShowFeedback(result.Outcome, _context.Config, _timeScale);
}
```

- [ ] **Step 5: Run the Closing dialogue after the practice block, before `Phase.Ready`**

Immediately after `yield return RunBlock(practice: true);` and before whatever sets `CurrentPhase = Phase.Ready;` (or the equivalent gate that follows), insert:

```csharp
yield return RunClosingDialogue();
```

and add the private coroutine method itself (anywhere among `SessionController`'s other private coroutine methods):

```csharp
private IEnumerator RunClosingDialogue()
{
    yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingPraise);
    yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingEncouragement);
    yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingWhatsNext);
    yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingReady);
    _dialogue.Hide();
}
```

Add `using OneBack.Presentation;` at the top of `SessionController.cs` if not already present.

- [ ] **Step 6: Run the full EditMode + PlayMode suite**

`tests-run` with no filter, both `testMode`s. Fix any compile errors from Step 1's exact-anchor assumptions not matching the real file (adjust the insertion point, not the design).

- [ ] **Step 7: Commit**

```bash
git add Assets/Scripts/Session/SessionController.cs
git commit -m "feat(dialogue): wire guided tutorial, practice narration, and closing dialogue into SessionController"
```

---

### Task 9: End-to-end verification

**Files:** none (verification only)

- [ ] **Step 1: Run the full test suite one more time** (`tests-run`, both `testMode`s, no filter) — confirm zero regressions, including `MainGameSceneTests`.

- [ ] **Step 2: Play the game end-to-end**

Use the `run` skill (or `editor-application-set-state` to enter Play mode + `screenshot-game-view`) to actually play through: Instructions gate → Guided Tutorial (answer wrong once on purpose, confirm it redraws a visibly different card pair and loops back rather than repeating the same two cards; then answer correctly) → the 4 real practice trials (confirm dialogue narration roughly tracks the card flips without desyncing badly) → Closing lines → Ready screen. Confirm the real Thai `FeedbackText`/`PracticeCoaching` copy still renders underneath/alongside the dialogue box exactly as before.

- [ ] **Step 3: Rebuild and republish WebGL** (only if the user asks for this in the same session — otherwise leave it to a separate explicit request, per this project's established pattern of confirming before a rebuild/publish cycle).

---

## Self-Review

**Spec coverage:** T-01..T-09 (Task 5), Q{n}-A..D + Feedback Bank (Task 6), C-01..C-04 (Task 8 Step 5), the no-timeout decision (Task 5's `WaitForAnswer` has no timeout branch at all), the fresh-pair-on-retry decision (Task 5's `DrawDemoPair` is called fresh every loop iteration) — all covered. The two "Open items" still listed in `docs/practice-tutorial-script.md` (exact box layout, Thai localization) are explicitly out of scope for this plan (Task 7 Step 8 handles layout iteration informally; localization is called out as a follow-up in Global Constraints).

**Placeholder scan:** the one intentional `TODO(implementer)` in Task 5 Step 1 is a deliberate pointer to copy real code from a file this plan's author couldn't fully quote (avoids fabricating `TrialRunnerTests.SetUp`'s exact `CardView`/`CardCatalog` construction) — flagged inline rather than invented. Task 8's "confirm the exact field name" note is the same kind of honest gap, not a skipped step. No other placeholders.

**Type consistency:** `DialogueLine`, `MascotDialogueStrings`, `MascotPortraits`, `DialogueController`, `GuidedTutorialRunner`, `PracticeNarrator` signatures are used identically across Tasks 2-3 (define) and 5-6, 8 (consume) — checked names (`ShowAndWaitForAdvance`, `Get`, `Run`, `NarrateReferenceThroughPrompt`, `ShowFeedback`) match every call site above.
