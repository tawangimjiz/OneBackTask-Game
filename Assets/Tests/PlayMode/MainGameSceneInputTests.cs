using System.Collections;
using NUnit.Framework;
using OneBack.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace OneBack.Tests
{
    /// <summary>
    /// The scene loaded and RUNNING, which is the gap that let the fix-round-1 blocker through.
    ///
    /// At commit cf0c342 the instrument could not collect a single response: the scene shipped a
    /// StandaloneInputModule while ProjectSettings has activeInputHandler: 1 (Input System package
    /// only, legacy UnityEngine.Input disabled), so the module threw InvalidOperationException every
    /// frame from UpdateModule and never activated. EventSystem.currentInputModule was NULL while
    /// the EventSystem itself reported active and enabled, so no pointer event could reach a button.
    ///
    /// 182 EditMode and 34 PlayMode tests were green while that was true. Every one of them examined
    /// the saved scene as a DOCUMENT - components present, fields wired, rects sized, fonts assigned
    /// - and a document check cannot see a component that refuses to run. This file exists to make
    /// that class of defect impossible to ship again, so keep at least one assertion here that only
    /// a running scene can answer.
    /// </summary>
    public sealed class MainGameSceneInputTests
    {
        private const string SceneName = "MainGame";

        [TearDown]
        public void RestoreTheAutoStart() =>
            OneBack.Session.SessionController.SuppressAutoStartForTests = false;

        private static IEnumerator LoadTheShippedScene()
        {
            // The shipped scene starts its own session now (fix round 1, B1). This fixture examines
            // the scene's input plumbing, not its flow, and a live session left running here would
            // go on driving trials into whatever test came next. Suppressed BEFORE the load,
            // because Start is queued the moment the scene activates.
            OneBack.Session.SessionController.SuppressAutoStartForTests = true;

            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);

            // One frame to complete the load, a second so every Awake/OnEnable has run and the
            // EventSystem has had an Update in which to activate a module. The bug being guarded
            // against only shows up once UpdateModule has actually been called.
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheLoadedSceneHasALiveInputModuleSoButtonsCanActuallyBeClicked()
        {
            yield return LoadTheShippedScene();

            var eventSystem = EventSystem.current;
            Assert.IsTrue(eventSystem != null,
                "No EventSystem.current after loading the scene. Nothing routes pointer events, so " +
                "YES, NO and START are all inert.");
            Assert.IsTrue(eventSystem.isActiveAndEnabled, "The EventSystem is not active.");

            // THE assertion. A module can be present in the YAML, pass every document check, and
            // still refuse to activate - which is exactly what StandaloneInputModule did here.
            Assert.IsTrue(eventSystem.currentInputModule != null,
                "EventSystem.currentInputModule is null on the loaded scene. An input module is " +
                "present in the scene but is not running, so no pointer event will ever reach a " +
                "button and the instrument cannot record a response or a reaction time. This is " +
                "what StandaloneInputModule does when activeInputHandler is 1.");
        }

        /// <summary>
        /// The response targets carry the press-onset seam and are reachable through ScreenRefs.
        ///
        /// This drives OnPointerDown directly rather than synthesising a device event, so it proves
        /// the SEAM's contract - a press raises the event, and Task 12 has something to subscribe to
        /// - and NOT the input plumbing above it. The test above is what covers the plumbing. Said
        /// plainly because a green test here would otherwise look like proof that a real tap works.
        /// </summary>
        [UnityTest]
        public IEnumerator PressingAResponseTargetRaisesOnsetBeforeAnyRelease()
        {
            yield return LoadTheShippedScene();

            var refs = Object.FindAnyObjectByType<ScreenRefs>(FindObjectsInactive.Include);
            Assert.IsTrue(refs != null, "No ScreenRefs in the loaded scene.");

            foreach (var target in new[] { refs.YesPress, refs.NoPress })
            {
                Assert.IsTrue(target != null, "A response target has no PressOnsetTarget.");

                int onsets = 0;
                PressOnsetTarget seen = null;
                target.Pressed += t => { onsets++; seen = t; };

                target.OnPointerDown(new PointerEventData(EventSystem.current));

                Assert.That(onsets, Is.EqualTo(1),
                    $"{target.name} did not raise Pressed on pointer-DOWN. Reaction time is " +
                    "measured from press onset; falling back to Button.onClick would fold the " +
                    "patient's press duration into every RT and would record a finger that slid " +
                    "off the target as an omission they never committed.");
                Assert.AreSame(target, seen,
                    "Pressed reported a different target than the one pressed, so a handler " +
                    "serving both buttons cannot tell YES from NO.");
            }
        }

        /// <summary>
        /// Spec 8.2's oversized targets exist because "tremor is common in this population". With an
        /// EventSystem present, Automatic navigation would let a keyboard Submit or an arrow key
        /// produce a response with completely different timing characteristics from a touch - a
        /// response not generated by the function being measured. In a browser tab that is a live
        /// surface, not a theoretical one.
        /// </summary>
        [UnityTest]
        public IEnumerator TheResponseButtonsCannotBeFiredByKeyboardNavigation()
        {
            yield return LoadTheShippedScene();

            var refs = Object.FindAnyObjectByType<ScreenRefs>(FindObjectsInactive.Include);
            Assert.IsTrue(refs != null, "No ScreenRefs in the loaded scene.");

            foreach (var button in new[] { refs.YesButton, refs.NoButton })
                Assert.That(button.navigation.mode, Is.EqualTo(UnityEngine.UI.Navigation.Mode.None),
                    $"{button.name} has navigation mode {button.navigation.mode}. A keyboard " +
                    "Submit could then produce a response without a touch.");
        }
    }
}
