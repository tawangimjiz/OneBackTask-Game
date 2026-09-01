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
        sprite.name = "Happy_cat";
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
