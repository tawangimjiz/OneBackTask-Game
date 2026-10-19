using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OneBack.Presentation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace OneBack.Presentation.EditorTests
{
    /// <summary>
    /// MainGame.unity is the object every later task wires into. Tasks 12-15 take their entire
    /// view surface from ScreenRefs, so a field left null here does not surface until a trial is
    /// running in front of a patient. The plan's verification step for this task was "look at a
    /// screenshot"; this file is that step made repeatable.
    ///
    /// EditMode rather than PlayMode: EditorSceneManager.OpenScene gives the saved scene exactly
    /// as it will ship, without a domain reload, and none of these checks need a running frame.
    /// The one check that DOES need a frame - that the card re-sizes when the canvas changes - is
    /// in ResponsiveCardLayoutTests under PlayMode.
    /// </summary>
    public sealed class MainGameSceneTests
    {
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string FontPath = "Assets/Resources/Fonts/Sarabun SDF.asset";

        /// <summary>
        /// Asserted, not just iterated. A reflection walk over ScreenRefs silently shrinks to
        /// nothing if the class is gutted, and silently skips a field whose type it does not
        /// understand - both of which look like a passing suite.
        /// </summary>
        private const int ExpectedScreenRefsFieldCount = 51;

        private Scene _scene;
        private ScreenRefs _refs;

        [SetUp]
        public void OpenTheSavedScene()
        {
            // Discard whatever the previous test left behind first: OpenScene on a path that is
            // already open returns the OPEN (possibly dirtied) scene rather than re-reading it
            // from disk, and the Show() tests below dirty it deliberately.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Assert.IsTrue(_scene.IsValid(),
                $"{ScenePath} did not open. Run OneBack/Build MainGame Scene.");

            _refs = _scene.GetRootGameObjects()
                .Select(go => go.GetComponentInChildren<ScreenRefs>(true))
                .FirstOrDefault(r => r != null);

            Assert.IsTrue(_refs != null, $"No ScreenRefs component anywhere in {ScenePath}.");
        }

        [OneTimeTearDown]
        public void LeaveAnEmptyScene()
        {
            // The Show() tests toggle GameObjects, which dirties the scene. Nothing here ever
            // saves, but leave the editor on a clean empty scene rather than a dirty MainGame.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>
        /// Every field Unity SERIALISES into the scene, which is not the same set as every PUBLIC
        /// field.
        ///
        /// Fix round 1: this was `BindingFlags.Public | Instance`. A `[SerializeField] private`
        /// field serialises into the scene exactly like a public one, and was invisible to BOTH
        /// guards here - neither the count nor the walk would have noticed one being added and left
        /// null. The reflection walk was chosen over a hand-written list precisely because a
        /// hand-written list decays silently; a walk with the wrong BindingFlags decays the same
        /// way, just less visibly.
        ///
        /// `[NonSerialized]` public fields are excluded for the same reason, from the other side:
        /// they are not in the scene, so the scene cannot be asked to wire them.
        /// </summary>
        private static FieldInfo[] ScreenRefsFields() =>
            typeof(ScreenRefs)
                .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(f => f.IsPublic
                            ? !Attribute.IsDefined(f, typeof(NonSerializedAttribute))
                            : Attribute.IsDefined(f, typeof(SerializeField)))
                .ToArray();

        // ---- wiring ----------------------------------------------------------

        [Test]
        public void ScreenRefsExposesExactlyTheFieldsThisGuardCountedOn()
        {
            var names = ScreenRefsFields().Select(f => f.Name).ToArray();

            Assert.That(names.Length, Is.EqualTo(ExpectedScreenRefsFieldCount),
                $"ScreenRefs now has {names.Length} public fields, not " +
                $"{ExpectedScreenRefsFieldCount}: [{string.Join(", ", names)}]. If you added a " +
                "field, wire it in BuildMainGameScene and update this number - the count is here " +
                "so a new field cannot be added without someone reading this message.");
        }

        [Test]
        public void EveryScreenRefsFieldIsWiredInTheSavedScene()
        {
            var checkedFields = new List<string>();

            foreach (var field in ScreenRefsFields())
            {
                object value = field.GetValue(_refs);
                Type type = field.FieldType;

                if (typeof(Object).IsAssignableFrom(type))
                {
                    // (Object)value != null uses Unity's overload, so a MISSING reference to a
                    // destroyed object fails here too. Assert.IsNotNull would not: it compares
                    // against real null and a destroyed Unity object is not real null.
                    Assert.IsTrue((Object)value != null,
                        $"ScreenRefs.{field.Name} is null in {ScenePath}. Every field here is a " +
                        "hard dependency of a later task; a null becomes a " +
                        "NullReferenceException mid-trial. Assign it in BuildMainGameScene.");
                }
                else if (type.IsArray && typeof(Object).IsAssignableFrom(type.GetElementType()))
                {
                    var array = (Array)value;
                    Assert.IsNotNull(array, $"ScreenRefs.{field.Name} is a null array in {ScenePath}.");
                    Assert.That(array.Length, Is.GreaterThan(0),
                        $"ScreenRefs.{field.Name} is an empty array in {ScenePath}.");

                    for (int i = 0; i < array.Length; i++)
                        Assert.IsTrue((Object)array.GetValue(i) != null,
                            $"ScreenRefs.{field.Name}[{i}] is null in {ScenePath}.");
                }
                else
                {
                    Assert.Fail(
                        $"ScreenRefs.{field.Name} is a {type.Name}, which this guard does not " +
                        "know how to check. Extend the guard rather than letting the field be " +
                        "skipped - a skipped field is an unguarded field.");
                }

                checkedFields.Add(field.Name);
            }

            Assert.That(checkedFields.Count, Is.EqualTo(ExpectedScreenRefsFieldCount),
                "The walk checked " + checkedFields.Count + " fields: " +
                string.Join(", ", checkedFields));
        }

        [Test]
        public void TheCatalogIsReachableAndActiveAtSceneLoad()
        {
            // CardCatalog.Awake runs the Resources load that spec 9.3's boot gate checks. If it
            // ever ends up under one of the five screens that are saved INACTIVE, Awake never
            // runs and the boot gate silently checks an empty deck.
            Assert.IsTrue(_refs.Catalog.gameObject.activeInHierarchy,
                "CardCatalog is not active in the saved scene, so its Awake will not run.");
        }

        // ---- spec 8.1: one canvas, screens toggled ---------------------------

        [Test]
        public void TheSixScreensAreSiblingsUnderTheOneCanvas()
        {
            var canvases = _scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<Canvas>(true))
                .ToArray();

            Assert.That(canvases.Length, Is.EqualTo(1),
                "Spec 8.1: every screen lives under a SINGLE canvas.");

            foreach (var screen in Screens())
                Assert.That(screen.transform.parent, Is.EqualTo(canvases[0].transform),
                    $"{screen.name} is not a direct child of the canvas.");
        }

        private GameObject[] Screens() => new[]
        {
            _refs.BootScreen, _refs.InstructionsScreen, _refs.ReadyScreen,
            _refs.TrialScreen, _refs.SummaryScreen, _refs.ErrorScreen
        };

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)]
        public void ShowActivatesExactlyOneScreenAndDeactivatesTheOtherFive(int index)
        {
            var screens = Screens();
            var target = screens[index];

            _refs.Show(target);

            for (int i = 0; i < screens.Length; i++)
                Assert.That(screens[i].activeSelf, Is.EqualTo(i == index),
                    $"Show({target.name}) left {screens[i].name} " +
                    (i == index ? "inactive" : "active") + ".");
        }

        [Test]
        public void TheSavedSceneShowsOnlyTheBootScreen()
        {
            // Spec 9.3: boot reads the URL params and fails loudly. Anything else on screen at
            // load would be a frame of the wrong screen before SessionController takes over.
            foreach (var screen in Screens())
                Assert.That(screen.activeSelf, Is.EqualTo(screen == _refs.BootScreen),
                    $"{screen.name} activeSelf is wrong in the SAVED scene.");
        }

        // ---- spec 8.2: the card ----------------------------------------------

        [Test]
        public void TheCardIsNotDrivenByAnAspectRatioFitter()
        {
            // AspectRatioFitter.FitInParent drives Anchors | AnchoredPosition | SizeDeltaX |
            // SizeDeltaY and stretches the card to fill its parent - on a full-screen TrialScreen
            // that is 1066x1600 at the reference resolution, i.e. the whole screen height, on top
            // of the prompt, the feedback and both buttons. Spec 8.2 says "never dominant".
            var fitter = _refs.CardImage.GetComponent<AspectRatioFitter>();

            Assert.IsTrue(fitter == null,
                "CardImage has an AspectRatioFitter. In FitInParent it overwrites the anchors " +
                "and sizeDelta set here and renders the card full-screen-height.");
        }

        [Test]
        public void TheCardCarriesTheResponsiveRuleAndTheReferenceSize()
        {
            // The rule lives on the SCREEN, not on the card: only a RectTransform that stretches
            // with the canvas is told when the screen resizes.
            var layout = _refs.TrialScreen.GetComponent<ResponsiveCardLayout>();
            Assert.IsTrue(layout != null,
                "TrialScreen has no ResponsiveCardLayout, so spec 8.2's 45% rule is a comment again.");
            Assert.That(layout.ShorterAxisFraction,
                Is.EqualTo(LayoutMath.CardShorterAxisFraction).Within(1e-4f));
            Assert.That(layout.Cards, Does.Contain(_refs.CardImage.rectTransform),
                "The trial screen's size rule does not list the card it is supposed to size.");
            Assert.IsTrue(_refs.CardImage.GetComponent<ResponsiveCardLayout>() == null,
                "The rule is on the card itself, where it never receives a resize callback.");

            var expected = LayoutMath.CardSize(new Vector2(1200f, 1600f));
            var rect = _refs.CardImage.rectTransform;

            Assert.That(rect.sizeDelta.x, Is.EqualTo(expected.x).Within(0.01f),
                $"card width baked into the scene is {rect.sizeDelta.x}, rule says {expected.x}");
            Assert.That(rect.sizeDelta.y, Is.EqualTo(expected.y).Within(0.01f),
                $"card height baked into the scene is {rect.sizeDelta.y}, rule says {expected.y}");

            Assert.IsTrue(_refs.CardImage.preserveAspect,
                "Image.preserveAspect is off, so a sprite would stretch inside the card rect.");
        }

        [Test]
        public void TheCardDoesNotFillTheScreen()
        {
            // The regression this whole task turned on, asserted in the crudest possible terms.
            var rect = _refs.CardImage.rectTransform.sizeDelta;

            Assert.That(rect.y, Is.LessThan(1600f * 0.9f),
                $"card is {rect.y} units tall against a 1600-unit reference height.");
            Assert.That(rect.x, Is.LessThan(1200f * 0.6f),
                $"card is {rect.x} units wide against a 1200-unit reference width.");
        }

        // ---- spec 8.2: the buttons -------------------------------------------

        [Test]
        public void TheResponseButtonsAreAnchoredProportionallyNotAtAFixedSize()
        {
            foreach (var button in new[] { _refs.YesButton, _refs.NoButton })
            {
                var rect = (RectTransform)button.transform;

                Assert.That(rect.anchorMax.x - rect.anchorMin.x,
                    Is.EqualTo(LayoutMath.ResponseButtonWidthFraction).Within(1e-4f),
                    $"{button.name} does not take {LayoutMath.ResponseButtonWidthFraction:P0} of " +
                    "the response panel's width. A fixed sizeDelta meets spec 8.2's 25% floor " +
                    "only at the reference aspect ratio.");

                Assert.That(rect.anchorMin.y, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(rect.anchorMax.y, Is.EqualTo(1f).Within(1e-4f));
                Assert.That(rect.sizeDelta.x, Is.EqualTo(0f).Within(0.01f),
                    $"{button.name} still carries a sizeDelta.x, which is added ON TOP of the " +
                    "anchored size and would push it past its share of the panel.");
                Assert.That(rect.sizeDelta.y, Is.EqualTo(0f).Within(0.01f),
                    $"{button.name} still carries a sizeDelta.y.");
            }

            var yes = (RectTransform)_refs.YesButton.transform;
            var no = (RectTransform)_refs.NoButton.transform;
            Assert.That(no.anchorMin.x, Is.GreaterThan(yes.anchorMax.x),
                "YES and NO have no gutter between them.");
        }

        [Test]
        public void TheResponsePanelUsesTheSpec82Insets()
        {
            var rect = (RectTransform)_refs.ResponsePanel.transform;

            Assert.That(rect.anchorMax.y, Is.EqualTo(LayoutMath.ResponsePanelTopFraction).Within(1e-4f));
            Assert.That(rect.offsetMin.x, Is.EqualTo(LayoutMath.ResponsePanelSideInset).Within(0.01f));
            Assert.That(rect.offsetMin.y, Is.EqualTo(LayoutMath.ResponsePanelBottomInset).Within(0.01f));
            Assert.That(rect.offsetMax.x, Is.EqualTo(-LayoutMath.ResponsePanelSideInset).Within(0.01f));
        }

        // ---- spec 8.6: Thai typography ---------------------------------------

        private TMP_Text[] AllLabels() => _scene.GetRootGameObjects()
            .SelectMany(go => go.GetComponentsInChildren<TMP_Text>(true))
            .ToArray();

        [Test]
        public void EveryLabelUsesTheSarabunAssetRatherThanTheTmpDefault()
        {
            var sarabun = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            Assert.IsTrue(sarabun != null, $"No font asset at {FontPath}.");

            var labels = AllLabels();
            Assert.That(labels.Length, Is.GreaterThan(0), "The scene has no TMP_Text at all.");

            foreach (var label in labels)
                Assert.That(label.font, Is.EqualTo(sarabun),
                    $"{Path(label.transform)} uses '{(label.font == null ? "null" : label.font.name)}'. " +
                    "The TMP default is LiberationSans, which has no Thai glyphs - the label " +
                    "would render Thai as boxes or in a Latin fallback face (spec 8.6).");
        }

        [Test]
        public void EveryLabelHasWrappingOffAndTheRaisedLineSpacing()
        {
            foreach (var label in AllLabels())
            {
                Assert.That(label.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap),
                    $"{Path(label.transform)} has wrapping on. Thai has no inter-word spaces and " +
                    "TMP ships no Thai segmentation, so auto-wrap breaks mid-word (spec 8.6).");
                Assert.That(label.lineSpacing, Is.EqualTo(25f).Within(0.01f),
                    $"{Path(label.transform)} lost the raised line spacing; stacked tone marks " +
                    "clip against the ascender (spec 8.6).");
            }
        }

        /// <summary>
        /// "Can a test see the five screens that are saved INACTIVE?" - measured, not assumed,
        /// because every other scene-wide check in this file depends on the answer.
        ///
        /// The answer turned out to be subtler than "use includeInactive". GetComponentsInChildren
        /// does not filter on activeInHierarchy; it stops DESCENDING at an inactive GameObject.
        /// So the same label is invisible when the search starts at the Canvas (traversal stops at
        /// the inactive screen) and visible when the search starts at the screen itself (the
        /// search root's own state is not what is being tested, and its children are active).
        ///
        /// The trap that matters: a scene-wide sweep rooted at the canvas or the scene roots -
        /// which is how you would naturally write one - silently examines ONE of the six screens
        /// and reports green. That is why AllLabels() passes true.
        /// </summary>
        [Test]
        public void AScenewideSweepSeesOneScreenOfSixUnlessItPassesIncludeInactive()
        {
            var canvas = _scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<Canvas>(true))
                .First().gameObject;

            int fromCanvasAll = canvas.GetComponentsInChildren<TMP_Text>(true).Length;
            int fromCanvasActiveOnly = canvas.GetComponentsInChildren<TMP_Text>(false).Length;
            int bootLabels = _refs.BootScreen.GetComponentsInChildren<TMP_Text>(true).Length;

            Assert.That(bootLabels, Is.GreaterThan(0), "The boot screen has no labels.");
            Assert.That(fromCanvasActiveOnly, Is.EqualTo(bootLabels),
                "Rooted at the canvas, the default overload should reach the boot screen and " +
                "nothing else - it stops descending at the five inactive screens.");
            Assert.That(fromCanvasAll, Is.GreaterThan(fromCanvasActiveOnly),
                $"The default overload found all {fromCanvasAll} labels, so the five inactive " +
                "screens are NOT being skipped after all and this file's assumption is stale.");

            // Rooted AT an inactive screen, however, the default overload still finds its labels:
            // the search root's own activeSelf is not applied. Recorded so nobody 'fixes' a test
            // that looked like it was checking nothing.
            foreach (var screen in Screens())
            {
                int all = screen.GetComponentsInChildren<TMP_Text>(true).Length;
                Assert.That(all, Is.GreaterThan(0), $"{screen.name} has no labels at all.");
                Assert.That(screen.GetComponentsInChildren<TMP_Text>(false).Length, Is.EqualTo(all),
                    $"{screen.name}: rooted at the screen itself, the two overloads disagree.");
            }
        }

        // ---- spec 8.8: feedback is text + icon + colour ----------------------

        [Test]
        public void FeedbackIconAndFeedbackTextAreDistinctObjects()
        {
            Assert.IsTrue(_refs.FeedbackIcon != null && _refs.FeedbackText != null);
            Assert.That(_refs.FeedbackIcon.gameObject, Is.Not.EqualTo(_refs.FeedbackText.gameObject),
                "Spec 8.8: feedback carries text AND icon AND colour, never colour alone. One " +
                "object cannot show both at their own sizes and positions.");
            Assert.That(_refs.FeedbackIcon.fontSize, Is.GreaterThan(_refs.FeedbackText.fontSize),
                "The icon is not visibly larger than the text; red/green discrimination degrades " +
                "with age, so the non-colour channel has to carry.");
        }

        // ---- spec 8.4: the instructions worked example ------------------------

        [Test]
        public void TheInstructionsScreenCarriesAWorkedExampleRow()
        {
            var cards = _refs.InstructionsExampleCards;

            // Read from the constant the builder uses, not a literal 3: two copies of the same
            // number in two files is the shape that lets the builder change and the guard agree
            // with its own stale copy.
            Assert.That(cards.Length,
                Is.GreaterThanOrEqualTo(LayoutMath.InstructionsExampleCardCount),
                "Spec 8.4 wants the rule shown with real card sprites. Fewer than " +
                $"{LayoutMath.InstructionsExampleCardCount} slots cannot show both halves of it - " +
                "a repeat and a non-repeat.");

            foreach (var card in cards)
            {
                Assert.IsTrue(card.transform.IsChildOf(_refs.InstructionsScreen.transform),
                    $"{card.name} is not on the instructions screen.");
                Assert.IsTrue(card.sprite == null,
                    $"{card.name} ships with a hardcoded sprite. Spec section 10: the card list " +
                    "is read from the folder at runtime, never hardcoded.");
            }

            var rule = _refs.InstructionsScreen.GetComponent<ResponsiveCardLayout>();
            Assert.IsTrue(rule != null,
                "The instructions screen has no size rule, so the worked-example cards keep a " +
                "fixed size on every device.");
            Assert.That(rule.ShorterAxisFraction,
                Is.EqualTo(LayoutMath.ExampleCardShorterAxisFraction).Within(1e-4f));

            foreach (var card in cards)
                Assert.That(rule.Cards, Does.Contain(card.rectTransform),
                    $"{card.name} is not listed in the instructions screen's size rule.");

            var expected = LayoutMath.CardSize(new Vector2(1200f, 1600f),
                                               LayoutMath.ExampleCardShorterAxisFraction);
            foreach (var card in cards)
                Assert.That(card.rectTransform.sizeDelta.x, Is.EqualTo(expected.x).Within(0.01f),
                    $"{card.name} was baked at the wrong size.");
        }

        // ---- input: the scene has to be a RUNNING PROGRAM, not just a document ----

        /// <summary>
        /// The fix-round-1 blocker, as a standing guard.
        ///
        /// The scene shipped a StandaloneInputModule while ProjectSettings has
        /// activeInputHandler: 1 (Input System package ONLY, legacy UnityEngine.Input disabled).
        /// StandaloneInputModule reads the legacy Input class, so at runtime it threw every frame
        /// and never activated: EventSystem.currentInputModule read back NULL. Every button in the
        /// instrument was inert. No responses, and therefore no reaction times.
        ///
        /// 182 EditMode and 34 PlayMode tests were green while that was true, because every one of
        /// them examined the scene as a DOCUMENT. This one is still a document check - see
        /// MainGameSceneInputTests in the PlayMode suite for the assertion that actually caught it,
        /// which loads the scene and reads currentInputModule. Both are kept: this one names the
        /// cause in milliseconds, that one proves the effect.
        /// </summary>
        [Test]
        public void TheEventSystemUsesAnInputModuleThisProjectsInputBackendCanDrive()
        {
            var eventSystems = _scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<EventSystem>(true))
                .ToArray();

            Assert.That(eventSystems.Length, Is.EqualTo(1),
                $"Expected exactly one EventSystem in {ScenePath}, found {eventSystems.Length}. " +
                "Zero means nothing routes pointer events; more than one means they fight.");

            var modules = eventSystems[0].GetComponents<BaseInputModule>();
            Assert.That(modules.Length, Is.GreaterThan(0),
                "The EventSystem has no BaseInputModule, so no pointer event can ever reach a " +
                "button.");

            foreach (var module in modules)
                Assert.IsFalse(module is StandaloneInputModule,
                    "The EventSystem carries a StandaloneInputModule, which reads the legacy " +
                    "UnityEngine.Input class. ProjectSettings.activeInputHandler is 1 (Input " +
                    "System package only), so this module throws InvalidOperationException every " +
                    "frame and never activates - leaving currentInputModule null and every " +
                    "button in the instrument inert. Use InputSystemUIInputModule.");

            Assert.IsTrue(modules.Any(m => m is InputSystemUIInputModule),
                "No InputSystemUIInputModule. With activeInputHandler: 1 that is the module that " +
                "can actually drive this scene.");
        }

        // ---- build settings ---------------------------------------------------

        [Test]
        public void TheSceneIsRegisteredAsBuildSceneZero()
        {
            var scenes = EditorBuildSettings.scenes;

            Assert.That(scenes.Length, Is.GreaterThan(0), "Build settings list no scenes at all.");
            Assert.That(scenes[0].path, Is.EqualTo(ScenePath),
                "MainGame.unity is not build scene 0. SceneManager loads by name only for scenes " +
                "in build settings, which is how the later PlayMode tests reach it.");
            Assert.IsTrue(scenes[0].enabled, "MainGame.unity is registered but disabled.");
        }

        // ---- dialogue box raycasting -------------------------------------------

        /// <summary>
        /// The dialogue box sits over the same screen region as the real Yes/No answer buttons
        /// during a trial's prompt phase (spec: the box occupies the bottom ~28% band; ResponsePanel
        /// lives inside that band too). DialogueController gates DialogueAdvanceButton's own
        /// raycastTarget at runtime (on only while actually waiting for an advance tap) - but that
        /// mechanism only protects the one graphic it toggles. Every OTHER graphic under the box
        /// (its background, the name plate and its label, the portrait, the body text, the advance
        /// indicator) defaults to raycastTarget=true the moment an Image or TMP_Text component is
        /// added, and a later sibling wins the hit test over ResponsePanel - so any one of them left
        /// on silently swallows every tap meant for the real answer buttons, hanging the Guided
        /// Tutorial's answer step forever (it has no timeout by design). This pins the contract the
        /// scene must uphold: DialogueAdvanceButton's own Image is the ONLY raycast target anywhere
        /// under DialogueBox.
        /// </summary>
        [Test]
        public void OnlyTheAdvanceButtonRaycastsAnywhereUnderTheDialogueBox()
        {
            Assert.IsNotNull(_refs.DialogueBox, "ScreenRefs.DialogueBox is not wired.");
            Assert.IsNotNull(_refs.DialogueAdvanceButton, "ScreenRefs.DialogueAdvanceButton is not wired.");

            var advanceButtonGraphic = _refs.DialogueAdvanceButton.GetComponent<Graphic>();
            Assert.IsNotNull(advanceButtonGraphic,
                "DialogueAdvanceButton has no Graphic component to serve as its raycast target.");

            var graphics = _refs.DialogueBox.GetComponentsInChildren<Graphic>(includeInactive: true);
            Assert.That(graphics.Length, Is.GreaterThan(1),
                "Expected several graphics under DialogueBox (background, name plate, portrait, " +
                "body text, indicator, advance button) - found too few to be a meaningful check.");

            foreach (var graphic in graphics)
            {
                bool isTheAdvanceButton = graphic == advanceButtonGraphic;
                Assert.AreEqual(isTheAdvanceButton, graphic.raycastTarget,
                    $"{Path(graphic.transform)}: raycastTarget should be " +
                    $"{(isTheAdvanceButton ? "true (this IS the advance button)" : "false")}, " +
                    $"was {graphic.raycastTarget}. A stray raycast target here can silently " +
                    "swallow every tap meant for the real Yes/No answer buttons underneath.");
            }
        }

        private static string Path(Transform t)
        {
            var parts = new List<string>();
            for (var current = t; current != null; current = current.parent)
                parts.Add(current.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
