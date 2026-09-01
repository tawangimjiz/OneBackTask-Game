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

    // NarrateReferenceThroughPrompt yields nested DialogueController.ShowAndHoldMs enumerators for the
    // Reference/Blank/Probe beats (per the plan's corrected wiring), so a plain routine.MoveNext() on
    // the outer routine only advances to the point of yielding that inner enumerator — it does not
    // execute the inner enumerator's body (Show() never runs). AdvanceOneBeat pumps both the outer step
    // and the yielded inner enumerator so Show() actually executes before the assertion. The final beat
    // (PracticePrompt) is a direct, un-wrapped _dialogue.Show(...) call — not nested — so it needs only
    // a plain MoveNext().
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
        Assert.AreEqual("Card 1 — take a good look.", _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.ReferenceMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual("...and away it goes.", _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.BlankMs / 1000f * 0.0002f + 0.02f);
        AdvanceOneBeat(routine);
        Assert.AreEqual("Here's the next card.\nCompare it to the one you just saw.", _bodyText.text);

        yield return new WaitForSecondsRealtime(cfg.ProbeMs / 1000f * 0.0002f + 0.02f);
        routine.MoveNext();
        Assert.AreEqual("Same as before? Yes or No —\nyou've got ten seconds.", _bodyText.text);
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
