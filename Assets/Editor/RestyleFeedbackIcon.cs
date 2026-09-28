using System.Linq;
using OneBack.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Patches the shipped scene's FeedbackIcon from a centre-overlay glyph into a small
    /// colour-coded corner badge - see ScreenRefs.FeedbackIconBadge / PositionFeedbackIcon and
    /// TrialRunner.SetFeedback for the runtime side.
    ///
    /// Reparents the EXISTING FeedbackIcon TMP_Text under a new FeedbackIconBadge Image rather
    /// than recreating it, so the font asset / wrapping / line-spacing wiring already on it
    /// survives untouched - same reasoning as AddSkipUI for doing this via a script rather than
    /// hand-edited YAML.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.RestyleFeedbackIcon.Run -logFile &lt;log&gt;
    /// </summary>
    public static class RestyleFeedbackIcon
    {
        private const string Tag = "[RestyleFeedbackIcon]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private static readonly Color Muted = new Color(0.45f, 0.47f, 0.55f);

        [MenuItem("OneBack/Restyle Feedback Icon")]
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

            if (refs.FeedbackIconBadge != null)
            {
                Debug.Log(Tag + " already wired; nothing to do.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            if (refs.FeedbackIcon == null) { Fail("ScreenRefs.FeedbackIcon is not wired."); return; }

            var iconGO = refs.FeedbackIcon.gameObject;
            var parent = iconGO.transform.parent;
            int siblingIndex = iconGO.transform.GetSiblingIndex();

            // ---- FeedbackIconBadge: takes the old FeedbackIcon's spot in the hierarchy ----
            var badgeGO = new GameObject("FeedbackIconBadge", typeof(RectTransform), typeof(Image));
            badgeGO.transform.SetParent(parent, false);
            badgeGO.transform.SetSiblingIndex(siblingIndex);
            var badgeImage = badgeGO.GetComponent<Image>();
            badgeImage.color = Muted;
            badgeImage.raycastTarget = false;

            // ---- Reparent the EXISTING glyph label under the badge, stretched to fill it ----
            iconGO.transform.SetParent(badgeGO.transform, false);
            var iconRt = refs.FeedbackIcon.rectTransform;
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            iconRt.sizeDelta = Vector2.zero;
            iconRt.anchoredPosition = Vector2.zero;
            refs.FeedbackIcon.fontSize = 50f;
            refs.FeedbackIcon.color = Color.white;

            refs.FeedbackIconBadge = badgeImage;
            refs.PositionFeedbackIcon(nearSkip: false);
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " FeedbackIconBadge added around the existing FeedbackIcon and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void Fail(string message)
        {
            Debug.LogError(Tag + " " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
