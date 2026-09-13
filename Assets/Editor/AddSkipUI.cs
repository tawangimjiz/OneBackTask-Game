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
    /// Adds ScreenRefs.SkipButton and the SkipConfirmPanel (text + Yes/No) to the shipped scene:
    /// a small button, visible during the Guided Tutorial and the 4 Practice trials only, that
    /// opens a modal "do you want to skip?" confirmation - see SessionController.
    /// HandleSkipButtonPress. Deliberately separate from DialogueBox/ResponsePanel, both of which
    /// have their own concurrent state this must never contend with.
    ///
    /// Same reasoning as AddPracticeCurtain/UpdateAdvanceIndicatorSprite for doing this via a
    /// script rather than hand-edited YAML: reliable sibling-index, font-asset, and
    /// cross-reference wiring.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddSkipUI.Run -logFile &lt;log&gt;
    /// </summary>
    public static class AddSkipUI
    {
        private const string Tag = "[AddSkipUI]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string FontPath = "Fonts/Sarabun SDF";

        [MenuItem("OneBack/Add Skip UI")]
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

            if (refs.SkipButton != null && refs.SkipConfirmPanel != null)
            {
                Debug.Log(Tag + " already wired; nothing to do.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            if (refs.TrialScreen == null) { Fail("ScreenRefs.TrialScreen is not wired."); return; }

            var font = Resources.Load<TMP_FontAsset>(FontPath);
            if (font == null) { Fail("could not load font asset at Resources/" + FontPath); return; }

            var parent = refs.TrialScreen.transform;

            // ---- SkipButton: small, top-right, above everything else on the trial screen ----
            var skipButtonGO = new GameObject("SkipButton", typeof(RectTransform), typeof(Image), typeof(Button));
            skipButtonGO.transform.SetParent(parent, false);
            SetRect(skipButtonGO, new Vector2(0.82f, 0.90f), new Vector2(0.98f, 0.97f));
            var skipButtonImage = skipButtonGO.GetComponent<Image>();
            skipButtonImage.color = new Color(0.25f, 0.25f, 0.3f, 0.92f);
            var skipButton = skipButtonGO.GetComponent<Button>();

            var skipButtonLabelGO = new GameObject("Label", typeof(RectTransform));
            skipButtonLabelGO.transform.SetParent(skipButtonGO.transform, false);
            SetRect(skipButtonLabelGO, Vector2.zero, Vector2.one);
            var skipButtonLabel = skipButtonLabelGO.AddComponent<TextMeshProUGUI>();
            ConfigureLabel(skipButtonLabel, font, Strings.SkipButtonLabel, 28f);

            // Right before DialogueBox if it exists (renders above ResponsePanel/PromptText,
            // below DialogueBox), otherwise just appended - either way it will still be moved
            // after DialogueBox below so it always renders on top of Dobby's box too.
            if (refs.DialogueBox != null)
                skipButtonGO.transform.SetSiblingIndex(refs.DialogueBox.transform.GetSiblingIndex() + 1);

            // ---- SkipConfirmPanel: full-screen modal, last sibling so it renders on top of all ----
            var panelGO = new GameObject("SkipConfirmPanel", typeof(RectTransform), typeof(Image));
            panelGO.transform.SetParent(parent, false);
            SetRect(panelGO, Vector2.zero, Vector2.one);
            var panelImage = panelGO.GetComponent<Image>();
            panelImage.color = new Color(0.08f, 0.08f, 0.1f, 0.9f);
            panelImage.raycastTarget = true;
            panelGO.transform.SetAsLastSibling();
            // Saved ACTIVE, same as DialogueBox/ResponsePanel: MainGameSceneTests'
            // AScenewideSweepSeesOneScreenOfSixUnlessItPassesIncludeInactive relies on every label
            // under an active screen (TrialScreen) starting active too, in the untouched saved
            // scene. SessionController.ClosePromptSurface explicitly hides this at runtime, the
            // same way it explicitly resets ResponsePanel rather than relying on the scene's own
            // saved state.

            var textGO = new GameObject("SkipConfirmText", typeof(RectTransform));
            textGO.transform.SetParent(panelGO.transform, false);
            SetRect(textGO, new Vector2(0.1f, 0.55f), new Vector2(0.9f, 0.75f));
            var confirmText = textGO.AddComponent<TextMeshProUGUI>();
            ConfigureLabel(confirmText, font, string.Empty, 36f);

            var yesGO = CreateConfirmButton(panelGO.transform, "SkipConfirmYesButton",
                new Vector2(0.25f, 0.35f), new Vector2(0.47f, 0.48f), Strings.Yes, font);
            var noGO = CreateConfirmButton(panelGO.transform, "SkipConfirmNoButton",
                new Vector2(0.53f, 0.35f), new Vector2(0.75f, 0.48f), Strings.No, font);

            refs.SkipButton = skipButton;
            refs.SkipConfirmPanel = panelGO;
            refs.SkipConfirmText = confirmText;
            refs.SkipConfirmYesButton = yesGO.GetComponent<Button>();
            refs.SkipConfirmNoButton = noGO.GetComponent<Button>();
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " SkipButton + SkipConfirmPanel added under " + parent.name +
                       " and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static GameObject CreateConfirmButton(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, string label, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            SetRect(go, anchorMin, anchorMax);
            go.GetComponent<Image>().color = new Color(0.25f, 0.25f, 0.3f, 1f);

            var labelGO = new GameObject("Label", typeof(RectTransform));
            labelGO.transform.SetParent(go.transform, false);
            SetRect(labelGO, Vector2.zero, Vector2.one);
            var tmp = labelGO.AddComponent<TextMeshProUGUI>();
            ConfigureLabel(tmp, font, label, 32f);

            return go;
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
