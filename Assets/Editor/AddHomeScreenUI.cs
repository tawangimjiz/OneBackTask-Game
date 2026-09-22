using System.Linq;
using OneBack.Presentation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Turns the Instructions screen into the Home screen: a tier picker (three buttons), a
    /// "how to play" reveal button, and Dobby + a background wash behind everything - see
    /// SessionController's Home-screen block and ScreenRefs' new Home-screen fields.
    ///
    /// Reuses the EXISTING InstructionsTitleText/InstructionsBodyText/InstructionsExampleCards/
    /// InstructionsButton objects and their scene position - nothing about the worked-example row
    /// or the continue button moves. This script only adds four new interactive elements plus two
    /// purely decorative ones (background, Dobby) as new siblings under InstructionsScreen.
    ///
    /// Same reasoning as AddSkipUI/UpdateAdvanceIndicatorSprite for doing this via a script rather
    /// than hand-edited YAML: reliable sibling-index, font-asset, and cross-reference wiring - and
    /// here, reading the EXISTING elements' live RectTransforms to lay out the new ones without
    /// overlapping them, which a YAML edit cannot do at all.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddHomeScreenUI.Run -logFile &lt;log&gt;
    /// </summary>
    public static class AddHomeScreenUI
    {
        private const string Tag = "[AddHomeScreenUI]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string FontPath = "Fonts/Sarabun SDF";
        private const string DobbyPortraitKey = "Greeting_cat";

        [MenuItem("OneBack/Add Home Screen UI")]
        public static void Run()
        {
            try
            {
                RunInternal();
            }
            catch (System.Exception e)
            {
                Debug.LogError(Tag + " threw: " + e);
                if (Application.isBatchMode) EditorApplication.Exit(2);
            }
        }

        private static void RunInternal()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var refs = Resources.FindObjectsOfTypeAll<ScreenRefs>()
                .FirstOrDefault(r => r.gameObject.scene == scene);
            if (refs == null) { Fail("no ScreenRefs found in " + ScenePath); return; }

            if (refs.TierEasyButton != null && refs.TierMediumButton != null &&
                refs.TierHardButton != null && refs.HowToPlayButton != null)
            {
                Debug.Log(Tag + " already wired; nothing to do.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            if (refs.InstructionsScreen == null) { Fail("ScreenRefs.InstructionsScreen is not wired."); return; }
            if (refs.Portraits == null) { Fail("ScreenRefs.Portraits is not wired."); return; }

            var font = Resources.Load<TMP_FontAsset>(FontPath);
            if (font == null) { Fail("could not load font asset at Resources/" + FontPath); return; }

            var dobbySprite = refs.Portraits.Get(DobbyPortraitKey);
            if (dobbySprite == null) { Fail("MascotPortraits has no sprite for '" + DobbyPortraitKey + "'."); return; }

            var parent = refs.InstructionsScreen.transform;

            // ---- Background wash: full-rect, drawn first so everything else sits on top ----
            var backgroundGO = new GameObject("HomeBackground", typeof(RectTransform), typeof(Image));
            backgroundGO.transform.SetParent(parent, false);
            SetRect(backgroundGO, Vector2.zero, Vector2.one);
            backgroundGO.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.10f, 1f);
            backgroundGO.transform.SetAsFirstSibling();

            // ---- Dobby: decorative, bottom-right, behind the interactive elements ----
            var dobbyGO = new GameObject("HomeDobbyImage", typeof(RectTransform), typeof(Image));
            dobbyGO.transform.SetParent(parent, false);
            SetRect(dobbyGO, new Vector2(0.68f, 0f), new Vector2(1f, 0.40f));
            var dobbyImage = dobbyGO.GetComponent<Image>();
            dobbyImage.sprite = dobbySprite;
            dobbyImage.preserveAspect = true;
            dobbyImage.raycastTarget = false;
            dobbyGO.transform.SetSiblingIndex(1);

            // ---- Tier picker: three buttons in the gap between the worked example (top ~0.38)
            // and the body text (bottom ~0.495) - see the class comment; those anchors were read
            // from the live scene, not guessed. ----
            var tierEasy = CreateTierButton(parent, "TierEasyButton",
                new Vector2(0.06f, 0.395f), new Vector2(0.32f, 0.465f), Strings.TierLabel(1), font);
            var tierMedium = CreateTierButton(parent, "TierMediumButton",
                new Vector2(0.37f, 0.395f), new Vector2(0.63f, 0.465f), Strings.TierLabel(2), font);
            var tierHard = CreateTierButton(parent, "TierHardButton",
                new Vector2(0.68f, 0.395f), new Vector2(0.94f, 0.465f), Strings.TierLabel(3), font);

            // ---- How-to-play: reveals InstructionsBodyText + InstructionsExampleCards, in the gap
            // between the title (top ~0.85) and the body text (bottom ~0.745). ----
            var howToPlayGO = new GameObject("HowToPlayButton", typeof(RectTransform), typeof(Image), typeof(Button));
            howToPlayGO.transform.SetParent(parent, false);
            SetRect(howToPlayGO, new Vector2(0.35f, 0.77f), new Vector2(0.65f, 0.83f));
            howToPlayGO.GetComponent<Image>().color = new Color(0.25f, 0.25f, 0.3f, 0.92f);
            var howToPlayButton = howToPlayGO.GetComponent<Button>();

            var howToPlayLabelGO = new GameObject("Label", typeof(RectTransform));
            howToPlayLabelGO.transform.SetParent(howToPlayGO.transform, false);
            SetRect(howToPlayLabelGO, Vector2.zero, Vector2.one);
            var howToPlayLabel = howToPlayLabelGO.AddComponent<TextMeshProUGUI>();
            ConfigureLabel(howToPlayLabel, font, Strings.InstructionsTitle, 30f);

            refs.TierEasyButton = tierEasy;
            refs.TierMediumButton = tierMedium;
            refs.TierHardButton = tierHard;
            refs.HowToPlayButton = howToPlayButton;
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " Home screen background, Dobby, tier picker and how-to-play button " +
                       "added under " + parent.name + " and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static Button CreateTierButton(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, string label, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            SetRect(go, anchorMin, anchorMax);
            // Runtime default; SessionController.UpdateTierButtonHighlights repaints this the
            // moment the Home screen appears, from whichever tier the URL/default resolved to.
            go.GetComponent<Image>().color = new Color(0.20f, 0.20f, 0.26f, 0.92f);

            var labelGO = new GameObject("Label", typeof(RectTransform));
            labelGO.transform.SetParent(go.transform, false);
            SetRect(labelGO, Vector2.zero, Vector2.one);
            var tmp = labelGO.AddComponent<TextMeshProUGUI>();
            ConfigureLabel(tmp, font, label, 30f);

            return go.GetComponent<Button>();
        }

        private static void ConfigureLabel(TMP_Text label, TMP_FontAsset font, string text, float fontSize)
        {
            label.font = font;
            label.text = text;
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            // Matches MainGameSceneTests.EveryLabelHasWrappingOffAndTheRaisedLineSpacing: Thai has
            // no inter-word spaces and TMP ships no Thai segmentation, so auto-wrap breaks
            // mid-word (spec 8.6); the raised spacing keeps stacked tone marks off the ascender.
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.lineSpacing = 25f;
        }

        private static void SetRect(GameObject go, Vector2 anchorMin, Vector2 anchorMax)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        private static void Fail(string message)
        {
            Debug.LogError(Tag + " " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
