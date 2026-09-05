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
    private Sprite _sprite;

    private sealed class CoroutineHost : MonoBehaviour { }

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("DialogueTestRig");
        _host = _root.AddComponent<CoroutineHost>();

        _box = new GameObject("DialogueBox", typeof(RectTransform));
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

        _sprite = Sprite.Create(new Texture2D(1, 1), new Rect(0, 0, 1, 1), Vector2.zero);
        _portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        _portraits.SetEntriesForTests(new[] { new MascotPortraits.Entry { Key = "Happy_cat", Sprite = _sprite } });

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
        Assert.AreSame(_sprite, _portraitImage.sprite);
    }

    [Test]
    public void Hide_DeactivatesBox()
    {
        _controller.Show(new DialogueLine("Dobby", "Happy_cat", "Hi there"));
        _controller.Hide();

        Assert.IsFalse(_box.activeSelf);
    }

    [UnityTest]
    public IEnumerator ShowAnimated_FadesInThenSettlesAtRestPosition()
    {
        var canvasGroup = _box.GetComponent<CanvasGroup>();
        var boxRect = _box.GetComponent<RectTransform>();
        Vector2 restPosition = boxRect.anchoredPosition;

        bool completed = false;
        _host.StartCoroutine(ShowThenFlag());
        yield return null;

        Assert.IsTrue(_box.activeSelf, "box should already be visible mid-fade-in");
        Assert.AreEqual("Hi there", _bodyText.text, "text should be set immediately, not eased in");
        Assert.Less(canvasGroup.alpha, 1f, "alpha should still be rising");
        Assert.Less(boxRect.anchoredPosition.y, restPosition.y, "box should still be below its rest position");
        Assert.IsFalse(completed);

        yield return new WaitForSecondsRealtime(0.1f); // 50ms duration * 1f scale, plus margin

        Assert.IsTrue(completed, "should have finished fading in");
        Assert.AreEqual(1f, canvasGroup.alpha, "alpha should settle at fully opaque");
        Assert.AreEqual(restPosition, boxRect.anchoredPosition, "box should settle exactly at its rest position");

        IEnumerator ShowThenFlag()
        {
            yield return _controller.ShowAnimated(new DialogueLine("Dobby", "Happy_cat", "Hi there"), 50, 1f);
            completed = true;
        }
    }

    [UnityTest]
    public IEnumerator HideAnimated_FadesThenDeactivatesBox()
    {
        _controller.Show(new DialogueLine("Dobby", "Happy_cat", "Hi there"));
        var canvasGroup = _box.GetComponent<CanvasGroup>();
        Assert.IsNotNull(canvasGroup, "Bind() should have added a CanvasGroup for HideAnimated to fade");

        bool completed = false;
        _host.StartCoroutine(HideThenFlag());
        yield return null;

        Assert.IsTrue(_box.activeSelf, "box should still be visible mid-fade");
        Assert.Less(canvasGroup.alpha, 1f, "alpha should have started fading");
        Assert.IsFalse(completed);

        yield return new WaitForSecondsRealtime(0.1f); // 50ms duration * 1f scale, plus margin

        Assert.IsTrue(completed, "should have finished fading");
        Assert.IsFalse(_box.activeSelf, "box should be deactivated once the fade completes");
        Assert.AreEqual(1f, canvasGroup.alpha, "alpha should reset to 1 so the next Show() is opaque");

        IEnumerator HideThenFlag()
        {
            yield return _controller.HideAnimated(50, 1f);
            completed = true;
        }
    }

    [UnityTest]
    public IEnumerator ShowTypedAndHoldMs_HoldOnlyStartsAfterTypingFinishes()
    {
        var line = new DialogueLine("Dobby", "Happy_cat", "Ten chars!"); // 10 chars
        const int holdMs = 100;

        bool completed = false;
        _host.StartCoroutine(RunThenFlag());
        yield return null;

        Assert.AreNotEqual(line.Text, _bodyText.text, "text should still be typing on the very first frame");

        // 10 chars * 25ms typing = 250ms, plus margin - long enough for typing to finish but NOT for
        // the 100ms hold on top of it, so this catches the hold starting to count too early (e.g.
        // from the moment Show() runs instead of from when typing actually finishes).
        yield return new WaitForSecondsRealtime(0.3f);
        Assert.AreEqual(line.Text, _bodyText.text, "typing should have finished by now");
        Assert.IsFalse(completed, "the hold should not have elapsed yet - it only starts once typing finishes");

        yield return new WaitForSecondsRealtime(0.15f); // remaining hold time, plus margin
        Assert.IsTrue(completed, "the hold should have elapsed once it actually started counting");

        IEnumerator RunThenFlag()
        {
            yield return _controller.ShowTypedAndHoldMs(line, holdMs, 1f);
            completed = true;
        }
    }

    [UnityTest]
    public IEnumerator ShowAndWaitForAdvance_TypesTextBeforeAllowingAdvance()
    {
        var line = new DialogueLine("Dobby", "Happy_cat", "Hello there friend"); // 19 chars

        bool completed = false;
        _host.StartCoroutine(RunThenFlag());
        yield return null;

        Assert.IsTrue(_box.activeSelf);
        Assert.AreNotEqual(line.Text, _bodyText.text,
            "text should still be typing, not fully revealed on the very first frame");
        Assert.IsFalse(_advanceIndicator.activeSelf,
            "WaitForAdvance should not start until the reveal finishes");

        // A tap while still typing must be silently ignored, the same way a stale tap before
        // WaitForAdvance starts always has been - RequestAdvance only honours one once
        // _advanceReady is true, and TypeBody runs before WaitForAdvance sets that.
        _advanceButton.onClick.Invoke();
        Assert.IsFalse(completed, "a tap during typing must not register");

        yield return new WaitForSecondsRealtime(0.6f); // 19 chars * 25ms * 1f scale, plus margin

        Assert.AreEqual(line.Text, _bodyText.text, "text should be fully revealed once typing finishes");
        Assert.IsTrue(_advanceIndicator.activeSelf, "WaitForAdvance should now be waiting for a tap");
        Assert.IsFalse(completed, "the earlier stale tap during typing must still not have registered");

        _advanceButton.onClick.Invoke();
        yield return new WaitForSecondsRealtime(0.2f); // settle-down animation

        Assert.IsTrue(completed, "the tap after typing finished should advance");

        IEnumerator RunThenFlag()
        {
            yield return _controller.ShowAndWaitForAdvance(line, 1f);
            completed = true;
        }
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
        // WaitForAdvance() no longer returns the instant the tap is detected: it first plays the
        // indicator's real-time "settle down" animation (DialogueController.SettleIndicatorDown,
        // SettleDurationSeconds), so this needs to wait that out rather than a single frame.
        yield return new WaitForSecondsRealtime(0.2f);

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
