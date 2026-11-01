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
    /// Adds the two exit buttons the CogniCare bridge needs (ScreenRefs.HomeExitButton on the Home
    /// screen, ScreenRefs.SummaryExitButton on the Summary screen) to the shipped scene. Both send the
    /// bridge's exit message - see SessionController.OnExitPressed.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -nographics -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddExitButtons.Run -logFile &lt;log&gt; -quit
    /// </summary>
    public static class AddExitButtons
    {
        private const string Tag = "[AddExitButtons]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string FontPath = "Fonts/Sarabun SDF";

        [MenuItem("OneBack/Add Exit Buttons")]
        public static void Run()
        {
            try { RunInternal(); }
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

            if (refs.HomeExitButton != null && refs.SummaryExitButton != null)
            {
                // Already created: only re-apply the Home button's layout, so moving it is a one-line change here.
                PlaceHomeExit(refs.HomeExitButton);
                EditorUtility.SetDirty(refs);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log(Tag + " already wired; Home exit button layout re-applied.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            if (refs.InstructionsScreen == null || refs.SummaryScreen == null)
            { Fail("ScreenRefs.InstructionsScreen / SummaryScreen is not wired."); return; }

            var font = Resources.Load<TMP_FontAsset>(FontPath);
            if (font == null) { Fail("could not load font asset at Resources/" + FontPath); return; }

            refs.HomeExitButton = CreateButton(refs.InstructionsScreen.transform, "ExitButton",
                HomeExitMin, HomeExitMax, Strings.ExitLabel, HomeExitFontSize, font);

            // Summary: bottom centre, under the score text.
            refs.SummaryExitButton = CreateButton(refs.SummaryScreen.transform, "ExitButton",
                new Vector2(0.28f, 0.12f), new Vector2(0.72f, 0.21f), Strings.BackToHubLabel, 40f, font);

            EditorUtility.SetDirty(refs);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " HomeExitButton + SummaryExitButton added and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        // Home: centred under the theme/sound row (anchors (0.30,0.14)-(0.49,0.20) and
        // (0.51,0.14)-(0.70,0.20)), the same 0.19 x 0.06 size and 24 pt label as those two buttons.
        private static readonly Vector2 HomeExitMin = new Vector2(0.405f, 0.06f);
        private static readonly Vector2 HomeExitMax = new Vector2(0.595f, 0.12f);
        private const float HomeExitFontSize = 24f;

        private static void PlaceHomeExit(Button button)
        {
            SetRect(button.gameObject, HomeExitMin, HomeExitMax);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.fontSize = HomeExitFontSize;
        }

        private static Button CreateButton(Transform parent, string name, Vector2 anchorMin,
            Vector2 anchorMax, string label, float fontSize, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            SetRect(go, anchorMin, anchorMax);
            go.GetComponent<Image>().color = new Color(0.25f, 0.25f, 0.3f, 0.92f);

            var labelGO = new GameObject("Label", typeof(RectTransform));
            labelGO.transform.SetParent(go.transform, false);
            SetRect(labelGO, Vector2.zero, Vector2.one);
            var tmp = labelGO.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.text = label;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            // Same label rules as every other label in the scene (MainGameSceneTests
            // .EveryLabelHasWrappingOffAndTheRaisedLineSpacing): Thai has no inter-word spaces.
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.lineSpacing = 25f;

            return go.GetComponent<Button>();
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
