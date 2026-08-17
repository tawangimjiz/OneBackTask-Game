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
    /// See spec section 8.2 for every constant used below; the ones that are RULES rather than
    /// constants live in OneBack.Presentation.LayoutMath so they can be tested.
    /// </summary>
    public static class BuildMainGameScene
    {
        public const string ScenePath = "Assets/Scenes/MainGame.unity";
        public const string FontPath = "Assets/Resources/Fonts/Sarabun SDF.asset";

        /// <summary>Number of worked-example card slots on the instructions screen (spec 8.4).</summary>
        public const int InstructionsExampleCardCount = 3;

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
                new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f), new Vector2(1000, 400));

            // Spec 8.4: "the rule, shown with real card sprites as a worked example". The sprites
            // are deliberately left empty - spec section 10 records that a hardcoded card list is
            // what broke the original prompt doc, so Task 15 fills these from CardCatalog, which
            // reads the folder.
            refs.InstructionsExampleCards = new Image[InstructionsExampleCardCount];
            for (int i = 0; i < InstructionsExampleCardCount; i++)
            {
                float x = 0.5f + (i - (InstructionsExampleCardCount - 1) * 0.5f) * 0.22f;
                refs.InstructionsExampleCards[i] = CardSlot(
                    $"ExampleCard{i}", screen.transform, new Vector2(x, 0.28f),
                    LayoutMath.ExampleCardShorterAxisFraction);
            }

            AddCardSizeRule(screen, LayoutMath.ExampleCardShorterAxisFraction,
                            refs.InstructionsExampleCards);

            return screen;
        }

        private static GameObject BuildReadyScreen(Transform parent, ScreenRefs refs)
        {
            var screen = Panel("ReadyScreen", parent);

            refs.ReadyTitleText = Label("Title", screen.transform, "", 60, Ink,
                new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f), new Vector2(1000, 140));

            // Anchored proportionally, like the response buttons: 50% of screen width and 12% of
            // screen height at every aspect ratio, rather than a fixed 520x150 that shrinks to
            // 29.7% of the width on a 16:10 tablet.
            refs.ReadyButton = BigButton("StartButton", screen.transform, "", 52,
                new Vector2(LayoutMath.ReadyButtonLeft, LayoutMath.ReadyButtonBottom),
                new Vector2(LayoutMath.ReadyButtonRight, LayoutMath.ReadyButtonTop));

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

            // Card: 45% of the shorter screen axis, aspect preserved (spec 8.2). Sized by
            // ResponsiveCardLayout, NOT by AspectRatioFitter - see that class for why.
            refs.CardImage = CardSlot("CardImage", screen.transform,
                new Vector2(0.5f, LayoutMath.CardAnchorY), LayoutMath.CardShorterAxisFraction);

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

            AddCardSizeRule(screen, LayoutMath.CardShorterAxisFraction, refs.CardImage);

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

        /// <summary>
        /// A card-shaped Image whose size follows spec 8.2's rule. No sprite: Task 12 assigns the
        /// card back and Task 15 the worked-example faces, both from CardCatalog.
        ///
        /// The size is baked at the REFERENCE resolution rather than read off the live canvas:
        /// in batch mode there is no Game View, so the canvas root's rect is whatever the editor
        /// last had, and the saved scene must not depend on that. AddCardSizeRule installs the
        /// component that recomputes it from the real canvas on the device.
        /// </summary>
        private static Image CardSlot(string name, Transform parent, Vector2 anchor, float fraction)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = LayoutMath.CardSize(ReferenceResolution, fraction);

            var image = go.GetComponent<Image>();
            image.color = CardPlaceholder;
            image.preserveAspect = true;

            return image;
        }

        /// <summary>
        /// Installs spec 8.2's card rule on the SCREEN PANEL, not on the cards.
        ///
        /// The panel stretches to the canvas, so it is told when the screen resizes; a card is
        /// anchored at a point, so it never is. See ResponsiveCardLayout - this cost a red
        /// PlayMode run to discover and there is a test that keeps it discovered.
        /// </summary>
        private static void AddCardSizeRule(GameObject screen, float fraction, params Image[] cards)
        {
            var rule = screen.AddComponent<ResponsiveCardLayout>();
            rule.ShorterAxisFraction = fraction;
            rule.Cards = System.Array.ConvertAll(cards, c => c.rectTransform);

            // Both setters above call Apply(), which reads the LIVE canvas rect - meaningless in
            // batch mode. Re-bake the reference size so the saved scene is reproducible.
            foreach (var card in cards)
                card.rectTransform.sizeDelta = LayoutMath.CardSize(ReferenceResolution, fraction);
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
            // Near-instant. It does not gate the click either way: Button.OnPointerClick calls
            // Press() -> onClick.Invoke() directly, while the tint runs as a non-blocking
            // CrossFadeColor started on pointer DOWN, so RT is never waiting on it.
            colors.fadeDuration = 0.05f;
            button.colors = colors;

            return button;
        }
    }
}
