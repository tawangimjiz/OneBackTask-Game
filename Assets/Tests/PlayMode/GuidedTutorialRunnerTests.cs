using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using OneBack.Core;
using OneBack.Presentation;
using OneBack.Session;

namespace OneBack.Tests
{
    public class GuidedTutorialRunnerTests
    {
        private GameObject _root;
        private CoroutineHost _host;

        // CardView/CardCatalog/Card Image rig, copied verbatim from TrialRunnerTests.SetUp
        // (Assets/Tests/PlayMode/TrialRunnerTests.cs) since GuidedTutorialRunner drives the same
        // CardView the real trials use, and the boot-gate/validation behaviour has to be honoured
        // here too rather than re-guessed.
        private CardCatalog _catalog;
        private CardView _cardView;

        private PressOnsetTarget _yesPress;
        private PressOnsetTarget _noPress;
        private CanvasGroup _responsePanel;
        private DialogueController _dialogue;
        private GameObject _dialogueBox;
        private Button _advanceButton;
        private GameObject _advanceIndicator;

        private sealed class CoroutineHost : MonoBehaviour { }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("TutorialTestRig");
            _host = _root.AddComponent<CoroutineHost>();

            // --- verbatim from TrialRunnerTests.SetUp: CardView/CardCatalog/Card Image ---
            _catalog = _root.AddComponent<CardCatalog>();
            _catalog.LoadNow();
            Assert.IsTrue(_catalog.TryValidate(out var catalogError), catalogError);

            var canvasGo = new GameObject("Canvas", typeof(Canvas));
            canvasGo.transform.SetParent(_root.transform, false);

            var imageGo = new GameObject("Card", typeof(Image));
            imageGo.transform.SetParent(canvasGo.transform, false);

            _cardView = _root.AddComponent<CardView>();
            _cardView.Bind(imageGo.GetComponent<Image>(), _catalog);
            // --- end verbatim block ---

            var panelGO = new GameObject("Panel");
            panelGO.transform.SetParent(canvasGo.transform, false);
            _responsePanel = panelGO.AddComponent<CanvasGroup>();

            var yesGO = new GameObject("Yes");
            yesGO.transform.SetParent(panelGO.transform, false);
            yesGO.AddComponent<Image>();
            yesGO.AddComponent<Button>();
            _yesPress = yesGO.AddComponent<PressOnsetTarget>();

            var noGO = new GameObject("No");
            noGO.transform.SetParent(panelGO.transform, false);
            noGO.AddComponent<Image>();
            noGO.AddComponent<Button>();
            _noPress = noGO.AddComponent<PressOnsetTarget>();

            // Dialogue rig - same construction as DialogueControllerTests.SetUp.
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
            _advanceIndicator = new GameObject("AdvanceIndicator");
            _advanceIndicator.transform.SetParent(_dialogueBox.transform);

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
            _dialogue.Bind(_dialogueBox, nameText, portraitImage, bodyText, _advanceButton, _advanceIndicator, portraits);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private void Tap() => _advanceButton.onClick.Invoke();

        // Waits for WaitForAdvance() to actually be armed (indicator active) before tapping, rather
        // than guessing a fixed real-time margin: the box's entrance fade (T-01 only) and, since the
        // typewriter effect was added, the per-line text reveal (DialogueController.TypeBody) both
        // delay WaitForAdvance's start by a real-time amount that scales with TimeScale AND, for
        // typing, with each line's own text length - a single guessed margin tuned for one beat
        // silently under-covers a longer one and drops the tap (RequestAdvance only honours a tap
        // once _advanceReady is true), shifting every subsequent tap by one.
        //
        // WaitForAdvance() also no longer returns the instant a tap is detected: it first plays the
        // indicator's real-time "settle down" animation (DialogueController.SettleIndicatorDown,
        // SettleDurationSeconds = 0.12f, deliberately NOT scaled by runner.TimeScale - see that
        // class's own comment on why), so this still waits that out after tapping.
        private IEnumerator TapAndSettle()
        {
            while (!_advanceIndicator.activeSelf) yield return null;
            Tap();
            yield return new WaitForSecondsRealtime(0.15f);
        }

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

            yield return TapAndSettle(); // greeting
            yield return TapAndSettle(); // self-intro
            yield return TapAndSettle(); // TutorialHavePlayedBefore (tap-gated too, like T-07)
            yield return new WaitForSecondsRealtime(0.05f); // box fade-out before the response
                                                              // panel opens, plus margin

            _noPress.RaisePressedForTests(); // "no" -> falls through into the walkthrough
            yield return null;

            yield return TapAndSettle(); // lead-in (the "no" answer's reply)
            yield return TapAndSettle(); // first card
            yield return new WaitForSecondsRealtime(0.05f); // 2000ms * 0.001 scale, plus margin
            yield return TapAndSettle(); // second card
            yield return TapAndSettle(); // TutorialQuestion (T-07 is tap-gated too)
            yield return new WaitForSecondsRealtime(0.05f); // box fade-out (DialogueCloseAnimationMs
                                                              // * 0.001 scale) before the response
                                                              // panel opens, plus margin

            _yesPress.RaisePressedForTests(); // answering Yes when isMatch=true is correct
            yield return null;

            yield return TapAndSettle(); // TutorialCorrect
            yield return TapAndSettle(); // TutorialReady
            yield return null;

            Assert.IsTrue(completed);
            Assert.IsFalse(_dialogueBox.activeSelf, "dialogue box should hide once the tutorial completes");
            Assert.IsFalse(runner.SkippedToScored, "a \"no\" answer should not set SkippedToScored");

            IEnumerator RunThenFlag()
            {
                yield return runner.Run();
                completed = true;
            }
        }

        [UnityTest]
        public IEnumerator Run_WrongAnswerRedrawsFreshPairThenSucceeds()
        {
            // First pass: reference=1, coin=1 (mismatch) -> DrawDifferentIndex draws a THIRD value
            // (5, != reference) for the probe -> answering Yes is WRONG.
            // Retry pass: reference=5, coin=0 (match, no extra draw needed) -> answering Yes is
            // correct.
            //
            // A mismatch pair costs 3 draws here (reference, coin, probe-candidate), not 2: the
            // probe for a "no" pair has to be an actual fresh random draw excluded from the
            // reference, not a value computed from the reference, or a fixed offset would make the
            // "different card" claim untestable/gameable. That is the whole point of
            // DrawDifferentIndex existing as a loop over _nextInt rather than e.g. "reference + 1".
            var draws = new Queue<int>(new[] { 1, 1, 5, 5, 0 });
            var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
                _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n);
            runner.TimeScale = 0.001f;

            bool completed = false;
            _host.StartCoroutine(RunThenFlag());
            yield return null;

            yield return TapAndSettle(); // greeting
            yield return TapAndSettle(); // self-intro
            yield return TapAndSettle(); // TutorialHavePlayedBefore (tap-gated too, like T-07)
            yield return new WaitForSecondsRealtime(0.05f); // box fade-out before the response
                                                              // panel opens, plus margin

            _noPress.RaisePressedForTests(); // "no" -> falls through into the walkthrough
            yield return null;

            yield return TapAndSettle(); // lead-in (the "no" answer's reply)
            yield return TapAndSettle(); // first card (attempt 1)
            yield return new WaitForSecondsRealtime(0.05f);
            yield return TapAndSettle(); // second card (attempt 1)
            yield return TapAndSettle(); // TutorialQuestion (T-07 is tap-gated too)
            yield return new WaitForSecondsRealtime(0.05f); // box fade-out before the response panel opens

            _yesPress.RaisePressedForTests(); // wrong: mismatch pair, correct answer was No
            yield return null;

            yield return TapAndSettle(); // TutorialWrong
            yield return TapAndSettle(); // first card (attempt 2, fresh pair)
            yield return new WaitForSecondsRealtime(0.05f);
            yield return TapAndSettle(); // second card (attempt 2)
            yield return TapAndSettle(); // TutorialQuestion (T-07 is tap-gated too)
            yield return new WaitForSecondsRealtime(0.05f); // box fade-out before the response panel opens

            _yesPress.RaisePressedForTests(); // correct this time: match pair
            yield return null;

            yield return TapAndSettle(); // TutorialCorrect
            yield return TapAndSettle(); // TutorialReady
            yield return null;

            Assert.IsTrue(completed, "should eventually complete after a redraw");
            Assert.AreEqual(0, draws.Count,
                "should have drawn exactly 5 random values across both attempts (3 for the " +
                "mismatched first attempt, 2 for the matched retry)");

            IEnumerator RunThenFlag()
            {
                yield return runner.Run();
                completed = true;
            }
        }

        [UnityTest]
        public IEnumerator Run_AnsweringYesToHavePlayedBeforeSkipsTheWalkthroughEntirely()
        {
            // No draws expected at all: DrawDemoPair must never be called once the patient skips
            // straight to scored, so an empty queue makes an unexpected draw fail loudly (Dequeue
            // on an empty Queue throws) rather than silently returning some other value.
            var draws = new Queue<int>();
            var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
                _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n);
            runner.TimeScale = 0.001f;

            bool completed = false;
            _host.StartCoroutine(RunThenFlag());
            yield return null;

            yield return TapAndSettle(); // greeting
            yield return TapAndSettle(); // self-intro
            yield return TapAndSettle(); // TutorialHavePlayedBefore
            yield return new WaitForSecondsRealtime(0.05f); // box fade-out before the response
                                                              // panel opens, plus margin

            Assert.IsFalse(completed, "should still be waiting for the have-you-played-before answer");

            _yesPress.RaisePressedForTests(); // "yes" -> skip everything else
            yield return null;

            Assert.IsTrue(completed,
                "a \"yes\" answer should complete Run() immediately, with no further taps needed");
            Assert.IsTrue(runner.SkippedToScored);
            Assert.IsFalse(_dialogueBox.activeSelf, "dialogue box should hide once skipped");

            IEnumerator RunThenFlag()
            {
                yield return runner.Run();
                completed = true;
            }
        }

        // Walks greeting -> self-intro -> have-played-before ("no") -> lead-in, leaving Run() on the
        // first demo card's beat.
        private IEnumerator IntoTheWalkthrough()
        {
            yield return TapAndSettle(); // greeting
            yield return TapAndSettle(); // self-intro
            yield return TapAndSettle(); // TutorialHavePlayedBefore
            yield return new WaitForSecondsRealtime(0.05f);
            _noPress.RaisePressedForTests();
            yield return null;
            yield return TapAndSettle(); // lead-in
        }

        // One demo pair: first card, gap, second card, question, then the given answer, waiting
        // until the runner has emitted its post-answer mark.
        private IEnumerator OneDemoPairThenAnswer(PressOnsetTarget press, List<TrialOutcome?> marks)
        {
            yield return TapAndSettle(); // first card
            yield return new WaitForSecondsRealtime(0.05f);
            yield return TapAndSettle(); // second card
            yield return TapAndSettle(); // TutorialQuestion
            yield return new WaitForSecondsRealtime(0.05f);
            int before = marks.Count;
            press.RaisePressedForTests();
            for (int i = 0; i < 60 && marks.Count == before; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator FeedbackMark_NullFirst_ThenHitWhileCorrectLineShows_ThenNull()
        {
            var draws = new Queue<int>(new[] { 3, 0 }); // match pair -> Yes is correct
            var marks = new List<TrialOutcome?>();
            var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
                _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n, marks.Add);
            runner.TimeScale = 0.001f;

            bool completed = false;
            _host.StartCoroutine(RunThenFlag());
            yield return null;

            CollectionAssert.AreEqual(new TrialOutcome?[] { null }, marks,
                "Run() must clear the badge before anything else, so no empty circle shows.");

            yield return IntoTheWalkthrough();
            CollectionAssert.AreEqual(new TrialOutcome?[] { null }, marks, "no mark before an answer");

            yield return OneDemoPairThenAnswer(_yesPress, marks);
            CollectionAssert.AreEqual(new TrialOutcome?[] { null, TrialOutcome.Hit }, marks,
                "a correct Yes on a match pair must show Hit while TutorialCorrect is still up");

            yield return TapAndSettle(); // TutorialCorrect
            CollectionAssert.AreEqual(new TrialOutcome?[] { null, TrialOutcome.Hit, null }, marks,
                "the mark must clear once TutorialCorrect is dismissed");

            yield return TapAndSettle(); // TutorialReady
            yield return null;
            Assert.IsTrue(completed);

            IEnumerator RunThenFlag()
            {
                yield return runner.Run();
                completed = true;
            }
        }

        [UnityTest]
        public IEnumerator FeedbackMark_WrongAnswersEmitMissOrFalseAlarmThenNullAndRetry()
        {
            // Attempt 1: reference=3, coin=0 (match), answered No -> Miss.
            // Attempt 2: reference=5 (!=3), coin=1 (mismatch), probe=7, answered Yes -> FalseAlarm.
            // Attempt 3: reference=9, coin=1 (mismatch), probe=2, answered No -> CorrectRejection.
            var draws = new Queue<int>(new[] { 3, 0, 5, 1, 7, 9, 1, 2 });
            var marks = new List<TrialOutcome?>();
            var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
                _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n, marks.Add);
            runner.TimeScale = 0.001f;

            bool completed = false;
            _host.StartCoroutine(RunThenFlag());
            yield return null;
            yield return IntoTheWalkthrough();

            yield return OneDemoPairThenAnswer(_noPress, marks);
            CollectionAssert.AreEqual(new TrialOutcome?[] { null, TrialOutcome.Miss }, marks);
            yield return TapAndSettle(); // TutorialWrong
            CollectionAssert.AreEqual(new TrialOutcome?[] { null, TrialOutcome.Miss, null }, marks);
            Assert.IsFalse(completed, "a wrong answer must loop back for a fresh pair");

            yield return OneDemoPairThenAnswer(_yesPress, marks);
            Assert.AreEqual(TrialOutcome.FalseAlarm, marks[marks.Count - 1]);
            yield return TapAndSettle(); // TutorialWrong
            Assert.IsNull(marks[marks.Count - 1]);
            Assert.IsFalse(completed);

            yield return OneDemoPairThenAnswer(_noPress, marks);
            Assert.AreEqual(TrialOutcome.CorrectRejection, marks[marks.Count - 1]);
            yield return TapAndSettle(); // TutorialCorrect
            yield return TapAndSettle(); // TutorialReady
            yield return null;

            CollectionAssert.AreEqual(new TrialOutcome?[]
            {
                null, TrialOutcome.Miss, null, TrialOutcome.FalseAlarm, null,
                TrialOutcome.CorrectRejection, null
            }, marks);
            Assert.IsTrue(completed);
            Assert.AreEqual(0, draws.Count);

            IEnumerator RunThenFlag()
            {
                yield return runner.Run();
                completed = true;
            }
        }

        /// <summary>
        /// RequestSkip() is checked cooperatively after each beat (CheckSkipAndFinish), never
        /// mid-wait - so calling it mid-walkthrough must NOT complete Run() until the beat
        /// currently showing is tapped through, and only THEN does the next checkpoint see the
        /// flag and finish. This is what lets it never need to interrupt WaitForAnswer().
        /// </summary>
        [UnityTest]
        public IEnumerator RequestSkip_DuringWalkthroughFinishesOnlyAtTheNextCheckpoint()
        {
            var draws = new Queue<int>(new[] { 3, 0 });
            var runner = new GuidedTutorialRunner(_dialogue, _cardView, deckSize: 22,
                _yesPress, _noPress, _responsePanel, n => draws.Dequeue() % n);
            runner.TimeScale = 0.001f;

            bool completed = false;
            _host.StartCoroutine(RunThenFlag());
            yield return null;

            yield return TapAndSettle(); // greeting
            yield return TapAndSettle(); // self-intro
            yield return TapAndSettle(); // TutorialHavePlayedBefore
            yield return new WaitForSecondsRealtime(0.05f);

            _noPress.RaisePressedForTests(); // continue into the walkthrough
            yield return null;

            yield return TapAndSettle(); // lead-in (now mid-walkthrough)

            runner.RequestSkip();
            Assert.IsFalse(completed,
                "skip must not complete until the currently-showing beat (first card) is tapped " +
                "through - it is not an interrupt");
            Assert.IsFalse(runner.SkippedToScored);

            yield return TapAndSettle(); // first card - the next checkpoint, picks up the skip

            Assert.IsTrue(completed, "should have finished once the next checkpoint saw the flag");
            Assert.IsTrue(runner.SkippedToScored);
            Assert.IsFalse(_dialogueBox.activeSelf, "dialogue box should hide once skipped");

            IEnumerator RunThenFlag()
            {
                yield return runner.Run();
                completed = true;
            }
        }
    }
}
