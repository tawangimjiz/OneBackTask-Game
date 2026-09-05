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
    private GameObject _box;
    private TMPro.TMP_Text _nameText;
    private Image _portraitImage;
    private TMPro.TMP_Text _bodyText;
    private DialogueController _dialogue;
    private GameObject _curtain;
    private PracticeNarrator _narrator;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("NarratorTestRig");
        _box = new GameObject("DialogueBox");
        _box.transform.SetParent(_root.transform);
        var nameGO = new GameObject("NameText");
        nameGO.transform.SetParent(_box.transform);
        _nameText = nameGO.AddComponent<TMPro.TextMeshProUGUI>();
        var portraitGO = new GameObject("Portrait");
        portraitGO.transform.SetParent(_box.transform);
        _portraitImage = portraitGO.AddComponent<Image>();
        var bodyGO = new GameObject("BodyText");
        bodyGO.transform.SetParent(_box.transform);
        _bodyText = bodyGO.AddComponent<TMPro.TextMeshProUGUI>();
        var buttonGO = new GameObject("AdvanceButton");
        buttonGO.transform.SetParent(_box.transform);
        buttonGO.AddComponent<Image>();
        var advanceButton = buttonGO.AddComponent<Button>();
        var indicator = new GameObject("AdvanceIndicator");
        indicator.transform.SetParent(_box.transform);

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
        _dialogue.Bind(_box, _nameText, _portraitImage, _bodyText, advanceButton, indicator, portraits);

        _curtain = new GameObject("PracticeCurtain");
        _curtain.transform.SetParent(_root.transform);
        _curtain.SetActive(false);

        _narrator = new PracticeNarrator(_dialogue, _curtain);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_root);

    // NarrateReferenceThroughPrompt yields nested DialogueController.ShowAndHoldMs enumerators for
    // every beat, including PracticePrompt (Q{n}-D no longer waits for a tap, unlike the Guided
    // Tutorial's T-07 - see the class-level comment on PromptVisibleMs), so a plain
    // routine.MoveNext() on the outer routine only advances to the point of yielding that inner
    // enumerator — it does not execute the inner enumerator's body (Show() never runs).
    // AdvanceOneBeat pumps both the outer step and the yielded inner enumerator so Show() actually
    // executes before the assertion.
    private static void AdvanceOneBeat(IEnumerator routine)
    {
        routine.MoveNext();
        (routine.Current as IEnumerator)?.MoveNext();
    }

    [UnityTest]
    public IEnumerator NarrateReferenceThroughPrompt_ShowsLinesInOrder()
    {
        var cfg = TierConfig.ForTier(1);
        var routine = _narrator.NarrateReferenceThroughPrompt(cfg, timeScale: 0.0002f);

        AdvanceOneBeat(routine);
        Assert.AreEqual(MascotDialogueStrings.PracticeReference.Text, _bodyText.text);
        Assert.IsTrue(_curtain.activeSelf,
            "the curtain should already be up by the time Dobby's first line shows");

        yield return new WaitForSecondsRealtime(cfg.ReferenceMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual(MascotDialogueStrings.PracticeBlank.Text, _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.BlankMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual(MascotDialogueStrings.PracticeProbe.Text, _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.ProbeMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual(MascotDialogueStrings.PracticePrompt.Text, _bodyText.text);
        Assert.IsTrue(_box.activeSelf, "the box should still be visible right after Q{n}-D shows");

        // 1000ms hold + 250ms fade, both at the 0.0002f timeScale, plus margin: PracticePrompt gets
        // out of the way on its own, without waiting for a tap - see the class comment on
        // PromptVisibleMs for why a tap-gate here would eat into the real, independently-running
        // response window.
        yield return new WaitForSecondsRealtime((1000 + 250) / 1000f * 0.0002f + 0.05f);

        // Same nested-enumerator shape as AdvanceOneBeat, but HideAnimated's own loop (unlike every
        // other beat's single Show()-then-yield) needs its OWN MoveNext() pumped to completion: at
        // this timeScale its scaled duration is far smaller than one real frame's
        // Time.unscaledDeltaTime, so the loop's first iteration already pushes elapsed past
        // duration and this converges in one or two calls, not a real 250ms wait.
        routine.MoveNext();
        var hide = routine.Current as IEnumerator;
        while (hide != null && hide.MoveNext()) { }

        Assert.IsFalse(_box.activeSelf, "the box should hide itself after the fixed delay");
        Assert.IsTrue(_curtain.activeSelf,
            "the curtain must still be up here - HideAnimated completing internally is not the " +
            "same as NarrateReferenceThroughPrompt's own SetActive(false) line having run yet");

        // Resumes NarrateReferenceThroughPrompt from right after its `yield return HideAnimated`,
        // running its own SetActive(false) line - pumping HideAnimated to completion above (via
        // `hide`, not `routine`) only ran HideAnimated's OWN body, not the outer method's next line.
        routine.MoveNext();
        Assert.IsFalse(_curtain.activeSelf,
            "the curtain should come down only once the box has actually finished hiding");
    }

    // [UnityTest] combined with multiple [TestCase] attributes does not compose in this project's
    // Unity Test Framework (1.7.0) — every case fails with "Method has non-void return value, but no
    // result is expected" regardless of attribute order. Looping over the cases inside a single
    // parameterless [UnityTest] covers the same 7 outcome-to-line mappings without that conflict.
    [UnityTest]
    public IEnumerator ShowFeedback_MapsEachOutcomeToExpectedLine()
    {
        var cfg = TierConfig.ForTier(1);
        var cases = new (TrialOutcome outcome, string expectedText)[]
        {
            (TrialOutcome.Hit, MascotDialogueStrings.FeedbackHit.Text),
            (TrialOutcome.CorrectRejection, MascotDialogueStrings.FeedbackHit.Text),
            (TrialOutcome.Miss, MascotDialogueStrings.FeedbackMiss.Text),
            (TrialOutcome.FalseAlarm, MascotDialogueStrings.FeedbackMiss.Text),
            (TrialOutcome.Omission, MascotDialogueStrings.FeedbackSlow.Text),
            (TrialOutcome.Anticipation, MascotDialogueStrings.FeedbackFast.Text),
            (TrialOutcome.Invalidated, MascotDialogueStrings.FeedbackSkip.Text),
        };

        foreach (var (outcome, expectedText) in cases)
        {
            yield return _narrator.ShowFeedback(outcome, cfg, timeScale: 0.0002f);
            Assert.AreEqual(expectedText, _bodyText.text, $"outcome={outcome}");
        }
    }

    /// <summary>
    /// If the previous trial's narration was StopCoroutine'd before reaching its own
    /// SetActive(false) (the patient answered before Dobby finished talking), the curtain would
    /// otherwise stay up forever with nothing left for it to protect - that trial is already over.
    /// ShowFeedback runs immediately after every trial regardless of how it ended, so its own
    /// defensive SetActive(false) is what actually guarantees this never happens.
    /// </summary>
    [UnityTest]
    public IEnumerator ShowFeedback_ClearsAnyCurtainLeftOverFromAnInterruptedNarration()
    {
        _curtain.SetActive(true); // simulates narration having been cut off mid-sequence

        yield return _narrator.ShowFeedback(TrialOutcome.Hit, TierConfig.ForTier(1), timeScale: 0.0002f);

        Assert.IsFalse(_curtain.activeSelf,
            "ShowFeedback should clear a curtain left active by an interrupted narration");
    }
}
