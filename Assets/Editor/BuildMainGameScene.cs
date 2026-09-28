using OneBack.Presentation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Builds Assets/Scenes/MainGame.unity from scratch. Rerunnable: it overwrites the scene,
    /// so layout changes are made here and regenerated rather than clicked in the Inspector.
    /// See spec section 8.2 for every constant used below; the ones that are RULES rather than
    /// constants live in OneBack.Presentation.LayoutMath so they can be tested.
    /// </summary>
    public static class BuildMainGameScene
    {
        public const string ScenePath = "Assets/Scenes/MainGame.unity";
        public const string FontPath = "Assets/Resources/Fonts/Sarabun SDF.asset";

        // Spec 8.2: reference resolution and match, chosen to behave in both orientations.
        private static readonly Vector2 ReferenceResolution = new Vector2(1200f, 1600f);
        private const float MatchWidthOrHeight = 0.5f;

        private static readonly Color Background = new Color(0.09f, 0.10f, 0.13f);
        private static readonly Color Ink = new Color(0.96f, 0.96f, 0.98f);
        private static readonly Color Muted = new Color(0.62f, 0.65f, 0.72f);
        private static readonly Color Positive = new Color(0.33f, 0.78f, 0.52f);
        private static readonly Color Negative = new Color(0.92f, 0.45f, 0.45f);
        private static readonly Color ButtonFill = new Color(0.18f, 0.21f, 0.28f);
        private static readonly Color CardPlaceholder = new Color(1f, 1f, 1f, 0.10f);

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

            // The session controller and the visibility watcher. Both are root objects: neither is
            // UI, and the watcher must keep ticking its gap detector regardless of which screen is
            // active - parented under a screen it would stop the moment that screen was hidden,
            // which is exactly when it has work to do.
            var watcherGo = new GameObject(OneBack.Session.VisibilityWatcher.ObjectName);
            watcherGo.AddComponent<OneBack.Session.VisibilityWatcher>();

            var controllerGo = new GameObject("SessionController");
            var controller = controllerGo.AddComponent<OneBack.Session.SessionController>();
            var refsField = typeof(OneBack.Session.SessionController)
                .GetField("_refs", System.Reflection.BindingFlags.NonPublic |
                                   System.Reflection.BindingFlags.Instance);
            refsField.SetValue(controller, refs);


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

            // InputSystemUIInputModule, NOT StandaloneInputModule.
            //
            // ProjectSettings/ProjectSettings.asset has activeInputHandler: 1 - the Input System
            // package ONLY, legacy UnityEngine.Input disabled. StandaloneInputModule reads legacy
            // Input, so it throws InvalidOperationException from UpdateModule() every frame and
            // never activates: EventSystem.currentInputModule reads back NULL with the EventSystem
            // active and enabled. That means no pointer events, which means YesButton, NoButton
            // and StartButton are inert and the instrument cannot collect a single response.
            //
            // No actions asset is assigned here on purpose. InputSystemUIInputModule.OnEnable
            // calls AssignDefaultActions() when nothing is serialised (package source
            // InputSystemUIInputModule.cs:1647), which wires the package's DefaultInputActions -
            // whose UI/Point and UI/Click bindings include <Touchscreen>. Note that this is NOT
            // the project-wide asset in EditorBuildSettings (com.unity.input.settings.actions):
            // that one is only assigned by the editor's Reset() hook, which AddComponent from a
            // script does not trigger. Assigning it here is not possible without also creating
            // InputActionReference sub-assets, which are runtime objects that do not survive
            // serialisation.
            new GameObject("EventSystem",
                typeof(UnityEngine.EventSystems.EventSystem),
                typeof(InputSystemUIInputModule));

            return canvas;
        }

        // ---- screen builders -------------------------------------------------

        private static GameObject BuildBootScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("BootScreen", parent);

            refs.BootStatusText = WideLabel("Loading", screen.transform, "...", 48, Muted,
                                           0.5f, 120f);
            return screen;
        }

        private static GameObject BuildInstructionsScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("InstructionsScreen", parent);

            refs.InstructionsTitleText =
                WideLabel("Title", screen.transform, "", 64, Ink, 0.88f, 100f);

            refs.InstructionsBodyText =
                WideLabel("Body", screen.transform, "", 44, Ink, 0.62f, 400f);

            // Spec 8.4: "the rule, shown with real card sprites as a worked example". The sprites
            // are deliberately left empty - spec section 10 records that a hardcoded card list is
            // what broke the original prompt doc, so Task 15 fills these from CardCatalog, which
            // reads the folder.
            int count = LayoutMath.InstructionsExampleCardCount;
            refs.InstructionsExampleCards = new Image[count];
            for (int i = 0; i < count; i++)
            {
                float x = 0.5f + (i - (count - 1) * 0.5f) * LayoutMath.ExampleCardSpacingFraction;
                refs.InstructionsExampleCards[i] = CardSlot(
                    $"ExampleCard{i}", screen.transform,
                    new Vector2(x, LayoutMath.ExampleCardAnchorY),
                    LayoutMath.ExampleCardShorterAxisFraction);
            }

            AddCardSizeRule(screen, LayoutMath.ExampleCardShorterAxisFraction,
                            capToTrialBand: false, cards: refs.InstructionsExampleCards);

            // Fix round 1 added a "ContinueButton" here (ScreenRefs.InstructionsButton) so this
            // screen's gate had a producer. Removed later: this screen became the Home screen, and
            // its tier picker (AddHomeScreenUI/SessionController.OnTierButtonPressed) both sets the
            // tier and releases the gate on its own, so there is no separate "start" control left
            // to build. LayoutMath.InstructionsButtonLeft/Right/Bottom/Top are unused now, kept for
            // the historical record rather than deleted out from under LayoutMathTests.

            return screen;
        }

        private static GameObject BuildReadyScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("ReadyScreen", parent);

            refs.ReadyTitleText = WideLabel("Title", screen.transform, "", 60, Ink, 0.62f, 140f);

            // Anchored proportionally, like the response buttons: 50% of screen width and 12% of
            // screen height at every aspect ratio, rather than a fixed 520x150 that shrinks to
            // 29.7% of the width on a 16:10 tablet.
            //
            // Navigation is left at Automatic here on purpose: nothing on this screen is timed,
            // and a keyboard Submit starting the block is harmless. That is NOT true of the two
            // response buttons - see BuildTrialScreen.
            refs.ReadyButton = BigButton("StartButton", screen.transform, "", 52,
                new Vector2(LayoutMath.ReadyButtonLeft, LayoutMath.ReadyButtonBottom),
                new Vector2(LayoutMath.ReadyButtonRight, LayoutMath.ReadyButtonTop));

            return screen;
        }

        private static GameObject BuildTrialScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("TrialScreen", parent);

            // Top row: Counter | PracticeBadge | Score. Their widths are BANDS of the canvas
            // width, and the badge is exactly what is left between the two side bands, so the
            // three can never intersect at any canvas width. The previous fixed 360/500/360
            // sizeDeltas overlapped at every portrait ratio in the device table.
            float side = LayoutMath.SideLabelWidthFraction;

            refs.CounterText = TopRowLabel("Counter", screen.transform, 40, Muted,
                TextAlignmentOptions.Left,
                0f, side, LayoutMath.SideLabelInset, 0f);

            refs.ScoreText = TopRowLabel("Score", screen.transform, 40, Muted,
                TextAlignmentOptions.Right,
                1f - side, 1f, 0f, LayoutMath.SideLabelInset);

            refs.PracticeBadge = TopRowLabel("PracticeBadge", screen.transform, 36, Positive,
                TextAlignmentOptions.Center,
                side, 1f - side, LayoutMath.TopRowGutter, LayoutMath.TopRowGutter);

            // Card: 45% of the shorter screen axis, aspect preserved (spec 8.2), CAPPED by the
            // free band between the prompt and the badge. Sized by ResponsiveCardLayout, NOT by
            // AspectRatioFitter - see that class for why.
            refs.CardImage = CardSlot("CardImage", screen.transform,
                new Vector2(0.5f, LayoutMath.CardAnchorY), LayoutMath.CardShorterAxisFraction,
                capToTrialBand: true);

            refs.PromptText = WideLabel("Prompt", screen.transform, "", 44, Ink,
                LayoutMath.PromptAnchorY, LayoutMath.PromptHeight);

            // Feedback icon: a small colour-coded badge, corner-pinned beside Score (or beside
            // SkipButton during the Guided Tutorial/Practice demo - see
            // ScreenRefs.PositionFeedbackIcon), not a centre-overlay glyph. Spec 8.8 only
            // requires text + icon + colour to appear TOGETHER for an outcome, not that they sit
            // next to each other on screen.
            var badgeGO = new GameObject("FeedbackIconBadge", typeof(RectTransform), typeof(Image));
            badgeGO.transform.SetParent(screen.transform, false);
            var badgeImage = badgeGO.GetComponent<Image>();
            badgeImage.color = Muted;
            badgeImage.raycastTarget = false;
            refs.FeedbackIconBadge = badgeImage;

            refs.FeedbackIcon = Label("FeedbackIcon", badgeGO.transform, "", 50, Color.white,
                                      Vector2.zero, Vector2.one, Vector2.zero);
            refs.FeedbackIcon.rectTransform.offsetMin = Vector2.zero;
            refs.FeedbackIcon.rectTransform.offsetMax = Vector2.zero;

            refs.PositionFeedbackIcon(nearSkip: false);

            refs.FeedbackText = WideLabel("FeedbackText", screen.transform, "", 46, Ink,
                LayoutMath.FeedbackTextAnchorY, LayoutMath.FeedbackTextHeight);

            // Response panel: two buttons, each >= 25% width and >= 120px tall (spec 8.2).
            var panelGo = new GameObject("ResponsePanel", typeof(RectTransform), typeof(CanvasGroup));
            panelGo.transform.SetParent(screen.transform, false);
            var panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0f, 0f);
            panelRt.anchorMax = new Vector2(1f, LayoutMath.ResponsePanelTopFraction);
            panelRt.offsetMin = new Vector2(LayoutMath.ResponsePanelSideInset,
                                            LayoutMath.ResponsePanelBottomInset);
            panelRt.offsetMax = new Vector2(-LayoutMath.ResponsePanelSideInset, 0f);
            refs.ResponsePanel = panelGo.GetComponent<CanvasGroup>();

            // Proportional anchors, not a fixed 440 sizeDelta: that is what makes spec 8.2's
            // ">= 25% of screen width" hold at every aspect ratio instead of only at 1200x1600.
            float w = LayoutMath.ResponseButtonWidthFraction;
            refs.YesButton = BigButton("YesButton", panelGo.transform, "", 52,
                new Vector2(0f, 0f), new Vector2(w, 1f));
            refs.NoButton = BigButton("NoButton", panelGo.transform, "", 52,
                new Vector2(1f - w, 0f), new Vector2(1f, 1f));

            refs.YesPress = MakeTimedResponseTarget(refs.YesButton);
            refs.NoPress = MakeTimedResponseTarget(refs.NoButton);

            AddCardSizeRule(screen, LayoutMath.CardShorterAxisFraction,
                            capToTrialBand: true, cards: refs.CardImage);

            return screen;
        }

        /// <summary>
        /// Turns a plain Button into a RESPONSE target: press-onset seam on, keyboard navigation
        /// off.
        ///
        /// Navigation off because with an EventSystem present, Automatic navigation lets a
        /// keyboard Submit or an arrow key fire a response button. In a browser tab that is a live
        /// surface - a stray key press produces a "response" whose timing has nothing to do with a
        /// touch, and nothing downstream could tell the two apart.
        /// </summary>
        private static PressOnsetTarget MakeTimedResponseTarget(Button button)
        {
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            return button.gameObject.AddComponent<PressOnsetTarget>();
        }

        private static GameObject BuildSummaryScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("SummaryScreen", parent);

            refs.SummaryTitleText = WideLabel("Title", screen.transform, "", 64, Ink, 0.72f, 120f);
            refs.SummaryDetailText = WideLabel("Detail", screen.transform, "", 48, Ink, 0.48f, 320f);

            return screen;
        }

        private static GameObject BuildErrorScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("ErrorScreen", parent);

            refs.ErrorText = WideLabel("ErrorText", screen.transform, "", 46, Negative, 0.5f, 400f);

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

        /// <summary>
        /// A card-shaped Image whose size follows spec 8.2's rule. No sprite: Task 12 assigns the
        /// card back and Task 15 the worked-example faces, both from CardCatalog.
        ///
        /// The size is baked at the REFERENCE resolution rather than read off the live canvas:
        /// in batch mode there is no Game View, so the canvas root's rect is whatever the editor
        /// last had, and the saved scene must not depend on that. AddCardSizeRule installs the
        /// component that recomputes it from the real canvas on the device.
        /// </summary>
        private static Image CardSlot(string name, Transform parent, Vector2 anchor, float fraction,
                                      bool capToTrialBand = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = BakedCardSize(fraction, capToTrialBand);

            var image = go.GetComponent<Image>();
            image.color = CardPlaceholder;
            image.preserveAspect = true;
            // A card-sized invisible tap-sink over the middle of the trial area is exactly the
            // thing nobody should have to debug later. Nothing raycasts except the buttons.
            image.raycastTarget = false;

            return image;
        }

        private static Vector2 BakedCardSize(float fraction, bool capToTrialBand)
        {
            var size = LayoutMath.CardSize(ReferenceResolution, fraction);
            if (!capToTrialBand) return size;

            float height = Mathf.Min(size.y, LayoutMath.MaxCardHeight(ReferenceResolution));
            return new Vector2(height * LayoutMath.CardAspect, height);
        }

        /// <summary>
        /// Installs spec 8.2's card rule on the SCREEN PANEL, not on the cards.
        ///
        /// The panel stretches to the canvas, so it is told when the screen resizes; a card is
        /// anchored at a point, so it never is. See ResponsiveCardLayout - this cost a red
        /// PlayMode run to discover and there is a test that keeps it discovered.
        /// </summary>
        private static void AddCardSizeRule(GameObject screen, float fraction, bool capToTrialBand,
                                            params Image[] cards)
        {
            var rule = screen.AddComponent<ResponsiveCardLayout>();
            rule.ShorterAxisFraction = fraction;
            rule.CapToTrialBand = capToTrialBand;
            rule.Cards = System.Array.ConvertAll(cards, c => c.rectTransform);

            // Every setter above calls Apply(), which reads the LIVE canvas rect - meaningless in
            // batch mode. Re-bake the reference size so the saved scene is reproducible.
            foreach (var card in cards)
                card.rectTransform.sizeDelta = BakedCardSize(fraction, capToTrialBand);
        }

        /// <summary>
        /// A sentence label: point-anchored vertically, but spanning the canvas width minus
        /// LayoutMath.WideLabelSideInset on each side.
        ///
        /// Spanning rather than a fixed sizeDelta because the old fixed widths did not survive
        /// the device table: Prompt and FeedbackText shipped at 1100 units on the 1095-unit-wide
        /// canvas of the 16:10 portrait row, i.e. 3 units off screen on each side.
        /// </summary>
        private static TMP_Text WideLabel(string name, Transform parent, string text, float size,
                                          Color color, float anchorY, float height)
        {
            var label = Label(name, parent, text, size, color,
                              new Vector2(0.5f, anchorY), new Vector2(0.5f, anchorY),
                              new Vector2(0f, height));

            XBand(label.rectTransform, 0f, 1f,
                  LayoutMath.WideLabelSideInset, LayoutMath.WideLabelSideInset);

            return label;
        }

        /// <summary>
        /// One of the three labels in the trial screen's top row.
        ///
        /// The height is NOT a parameter. All three share LayoutMath.TopRowHeight because
        /// MaxCardHeight's upper bound is "the bottom of the top row": with two different heights
        /// that bound would be the lower of them, and the card would have to shrink to clear a
        /// label it can only ever reach horizontally. Taking the height out of the signature makes
        /// that true by construction rather than by everyone remembering to pass the same number.
        /// </summary>
        private static TMP_Text TopRowLabel(string name, Transform parent, float size, Color color,
                                            TextAlignmentOptions align,
                                            float anchorL, float anchorR,
                                            float insetL, float insetR)
        {
            var label = Label(name, parent, "", size, color,
                              new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                              new Vector2(0f, LayoutMath.TopRowHeight));

            var rt = label.rectTransform;
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -LayoutMath.TopRowInset);
            XBand(rt, anchorL, anchorR, insetL, insetR);

            label.alignment = align;
            return label;
        }

        /// <summary>
        /// Converts a point-anchored rect's X axis into a stretched BAND of the parent, without
        /// touching its Y axis. offsetMin.y / offsetMax.y are read back and written unchanged
        /// because the Y anchors are equal and therefore unaffected by the X anchor change.
        /// </summary>
        private static void XBand(RectTransform rt, float anchorL, float anchorR,
                                  float insetL, float insetR)
        {
            rt.pivot = new Vector2(0.5f, rt.pivot.y);
            rt.anchorMin = new Vector2(anchorL, rt.anchorMin.y);
            rt.anchorMax = new Vector2(anchorR, rt.anchorMax.y);
            rt.offsetMin = new Vector2(insetL, rt.offsetMin.y);
            rt.offsetMax = new Vector2(-insetR, rt.offsetMax.y);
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
            // Thai: breaks are explicit (spec 8.6). enableWordWrapping is [Obsolete] in this TMP.
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.lineSpacing = 25f;            // raised for stacked tone marks (spec 8.6)
            t.overflowMode = TextOverflowModes.Overflow;
            // No label is a tap target. A raycasting label stretched across the trial area
            // silently eats presses that were aimed at whatever is behind it.
            t.raycastTarget = false;

            return t;
        }

        /// <summary>
        /// A button sized by ANCHORS rather than by sizeDelta, so it keeps its share of the
        /// screen at every aspect ratio (spec 8.2).
        /// </summary>
        private static Button BigButton(string name, Transform parent, string label, float size,
                                        Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var image = go.GetComponent<Image>();
            image.color = ButtonFill;
            image.raycastTarget = true;     // the ONLY raycast targets in the scene

            // The label stretches with the button for the same reason the button stretches with
            // the screen - a fixed sizeDelta here would clip the Thai label on a narrow canvas.
            var text = Label("Label", go.transform, label, size, Ink,
                             Vector2.zero, Vector2.one, Vector2.zero);
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
            text.rectTransform.anchoredPosition = Vector2.zero;

            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(0.26f, 0.30f, 0.40f);
            colors.pressedColor = new Color(0.32f, 0.38f, 0.50f);
            // Near-instant, and it gates nothing: the tint runs as a non-blocking CrossFadeColor
            // started on pointer DOWN, in the same frame PressOnsetTarget raises its event.
            colors.fadeDuration = 0.05f;
            button.colors = colors;

            return button;
        }
    }
}
