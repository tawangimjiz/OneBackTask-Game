using System.Linq;
using OneBack.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Removes Dobby from the Home screen and restacks the tier picker + "how to play" button
    /// into a single centered vertical column (title, then Level 1/2/3, then How to Play below) -
    /// matching a reference mockup's LAYOUT only. Colors are untouched: every button keeps
    /// whatever fill AddHomeScreenUI/SessionController already gave it (the dark unselected/orange
    /// selected tier tint, the neutral how-to-play tint), and the background wash stays the same
    /// dark navy.
    ///
    /// Repositions the EXISTING TierEasyButton/TierMediumButton/TierHardButton/HowToPlayButton
    /// RectTransforms rather than recreating them, so ScreenRefs' wiring and every SessionController
    /// listener are untouched - only their anchors change.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.RestyleHomeScreen.Run -logFile &lt;log&gt;
    /// </summary>
    public static class RestyleHomeScreen
    {
        private const string Tag = "[RestyleHomeScreen]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string DobbyName = "HomeDobbyImage";

        [MenuItem("OneBack/Restyle Home Screen")]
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

            if (refs.InstructionsScreen == null) { Fail("ScreenRefs.InstructionsScreen is not wired."); return; }
            if (refs.TierEasyButton == null || refs.TierMediumButton == null ||
                refs.TierHardButton == null || refs.HowToPlayButton == null)
            {
                Fail("Home's tier picker / how-to-play button is not wired yet - run " +
                     "OneBack.EditorTools.AddHomeScreenUI.Run first.");
                return;
            }

            var dobby = refs.InstructionsScreen.transform.Find(DobbyName);
            if (dobby != null)
            {
                Object.DestroyImmediate(dobby.gameObject);
                Debug.Log(Tag + " removed '" + DobbyName + "'.");
            }
            else
            {
                Debug.Log(Tag + " no '" + DobbyName + "' child; already removed.");
            }

            // Centered vertical column, widest at the top (the three tier buttons, same width),
            // narrower for How to Play below - matching the reference mockup's proportions.
            SetRect(refs.TierEasyButton.transform, new Vector2(0.35f, 0.62f), new Vector2(0.65f, 0.70f));
            SetRect(refs.TierMediumButton.transform, new Vector2(0.35f, 0.51f), new Vector2(0.65f, 0.59f));
            SetRect(refs.TierHardButton.transform, new Vector2(0.35f, 0.40f), new Vector2(0.65f, 0.48f));
            SetRect(refs.HowToPlayButton.transform, new Vector2(0.40f, 0.30f), new Vector2(0.60f, 0.36f));

            EditorUtility.SetDirty(refs);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " Home screen restacked into a vertical column.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void SetRect(Transform t, Vector2 anchorMin, Vector2 anchorMax)
        {
            var rect = (RectTransform)t;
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
