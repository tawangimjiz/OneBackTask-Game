using System.IO;
using System.Linq;
using OneBack.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Patches the shipped scene's feedback badge (added by RestyleFeedbackIcon) with real
    /// tick/cross marks instead of the √/× text glyph, and gives it a circular background
    /// instead of a flat square - matching the reference icon the clinician asked for.
    /// See ScreenRefs.FeedbackCheckMark/FeedbackCrossMark and TrialRunner.SetFeedback for the
    /// runtime side.
    ///
    /// Both marks and the circle are plain UI Images with no sprite asset dependency:
    /// Resources.GetBuiltinResource("Checkmark.psd"/"Knob.psd") does not resolve on this Unity
    /// version (logged "could not be loaded from the resource file" when first tried here), so
    /// the circle is baked to a small PNG under Assets/Generated (a real tracked asset, not an
    /// Editor-only one, so it survives a WebGL build) and the tick/cross are plain rotated bars -
    /// vector-crisp at any size, and nothing to import.
    ///
    /// Rerunning this script rebuilds CheckMark/CrossMark from scratch rather than patching them
    /// in place, so a half-wired result from an earlier attempt can never linger.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddFeedbackCheckCrossMarks.Run -logFile &lt;log&gt;
    /// </summary>
    public static class AddFeedbackCheckCrossMarks
    {
        private const string Tag = "[AddFeedbackCheckCrossMarks]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string CirclePngPath = "Assets/Generated/UI/FeedbackBadgeCircle.png";

        [MenuItem("OneBack/Add Feedback Check-Cross Marks")]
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

            if (refs.FeedbackIconBadge == null)
            {
                Fail("ScreenRefs.FeedbackIconBadge is not wired - run RestyleFeedbackIcon first.");
                return;
            }

            // Rebuilt from scratch every run - see class comment.
            if (refs.FeedbackCheckMark != null) Object.DestroyImmediate(refs.FeedbackCheckMark);
            if (refs.FeedbackCrossMark != null) Object.DestroyImmediate(refs.FeedbackCrossMark);

            var badgeTransform = refs.FeedbackIconBadge.transform;

            var circle = LoadOrBakeCircleSprite();
            refs.FeedbackIconBadge.sprite = circle;
            refs.FeedbackIconBadge.type = Image.Type.Simple;

            // ---- CheckMark: two plain bars, short arm then long arm, meeting at a vertex ----
            var checkGO = new GameObject("CheckMark", typeof(RectTransform));
            checkGO.transform.SetParent(badgeTransform, false);
            SetCenteredRect(checkGO, Vector2.zero);
            CreateLineSegment(checkGO.transform, new Vector2(-16f, 2f), new Vector2(-4f, -12f), 9f);
            CreateLineSegment(checkGO.transform, new Vector2(-4f, -12f), new Vector2(18f, 16f), 9f);
            checkGO.SetActive(false);

            // ---- CrossMark: two symmetric bars through the centre ----
            var crossGO = new GameObject("CrossMark", typeof(RectTransform));
            crossGO.transform.SetParent(badgeTransform, false);
            SetCenteredRect(crossGO, Vector2.zero);
            CreateLineSegment(crossGO.transform, new Vector2(-15f, 15f), new Vector2(15f, -15f), 10f);
            CreateLineSegment(crossGO.transform, new Vector2(-15f, -15f), new Vector2(15f, 15f), 10f);
            crossGO.SetActive(false);

            refs.FeedbackCheckMark = checkGO;
            refs.FeedbackCrossMark = crossGO;
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " CheckMark + CrossMark (re)built under FeedbackIconBadge and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// A small, once-baked circle PNG. Deliberately under Assets/Generated (not Assets/Editor
        /// - see class comment) so it ships with the player.
        /// </summary>
        private static Sprite LoadOrBakeCircleSprite()
        {
            if (!File.Exists(CirclePngPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CirclePngPath));

                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                float radius = size / 2f;
                var center = new Vector2(radius, radius);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                        // ~1px anti-aliased edge; hard-1 well inside, hard-0 well outside.
                        float alpha = Mathf.Clamp01(radius - d);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                tex.Apply();
                File.WriteAllBytes(CirclePngPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(CirclePngPath);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(CirclePngPath);
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(CirclePngPath);
        }

        /// <summary>A single rotated bar from one local point to another, pivoted at its own
        /// start so its length/angle fall straight out of the two endpoints.</summary>
        private static void CreateLineSegment(Transform parent, Vector2 from, Vector2 to, float thickness)
        {
            var go = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            float length = Vector2.Distance(from, to);
            float angle = Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg;
            rt.sizeDelta = new Vector2(length, thickness);
            rt.anchoredPosition = from;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);

            var image = go.GetComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;
        }

        private static void SetCenteredRect(GameObject go, Vector2 size)
        {
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
        }

        private static void Fail(string message)
        {
            Debug.LogError(Tag + " " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
