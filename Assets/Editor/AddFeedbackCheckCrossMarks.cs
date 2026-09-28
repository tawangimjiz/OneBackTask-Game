using System;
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
    /// Patches the shipped scene's feedback badge (added by RestyleFeedbackIcon) with two
    /// pre-baked "pretty" icons - a glossy green tick-in-a-circle and a glossy red cross-in-a-
    /// circle, each with a soft drop shadow, a top-lit gradient and a subtle darker rim, matching
    /// the reference icon the clinician asked for. See ScreenRefs.FeedbackCheckMark/
    /// FeedbackCrossMark and TrialRunner.SetFeedback for the runtime side, which only ever
    /// SetActive()s one of these two GameObjects - it never touches their pixels.
    ///
    /// Baked as plain PNGs under Assets/Generated (a real tracked asset, not an Editor-only one,
    /// so it survives a WebGL build) with a small per-pixel signed-distance renderer - no external
    /// sprite or package dependency (Resources.GetBuiltinResource("Checkmark.psd"/"Knob.psd")
    /// does not resolve on this Unity version - see RestyleFeedbackIcon's own history). A
    /// point-to-SEGMENT distance naturally rounds the tick/cross's stroke ends, which is what
    /// gives them their soft look instead of hard rectangular bar ends.
    ///
    /// Rerunning this script rebuilds both sprites and both GameObjects from scratch, so a
    /// half-wired result from an earlier attempt can never linger.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddFeedbackCheckCrossMarks.Run -logFile &lt;log&gt;
    /// </summary>
    public static class AddFeedbackCheckCrossMarks
    {
        private const string Tag = "[AddFeedbackCheckCrossMarks]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string CheckPngPath = "Assets/Generated/UI/FeedbackBadgeCheck.png";
        private const string CrossPngPath = "Assets/Generated/UI/FeedbackBadgeCross.png";

        private static readonly Color GreenBase = new Color(0.13f, 0.66f, 0.27f);
        private static readonly Color RedBase = new Color(0.85f, 0.20f, 0.16f);

        [MenuItem("OneBack/Add Feedback Check-Cross Marks")]
        public static void Run()
        {
            try
            {
                RunInternal();
            }
            catch (Exception e)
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
            if (refs.FeedbackCheckMark != null) UnityEngine.Object.DestroyImmediate(refs.FeedbackCheckMark);
            if (refs.FeedbackCrossMark != null) UnityEngine.Object.DestroyImmediate(refs.FeedbackCrossMark);

            var badgeTransform = refs.FeedbackIconBadge.transform;

            var checkSprite = LoadOrBakeSprite(CheckPngPath, tex => PaintBadge(tex, GreenBase, isCheck: true));
            var crossSprite = LoadOrBakeSprite(CrossPngPath, tex => PaintBadge(tex, RedBase, isCheck: false));

            var checkGO = new GameObject("CheckMark", typeof(RectTransform), typeof(Image));
            checkGO.transform.SetParent(badgeTransform, false);
            SetCenteredRect(checkGO, new Vector2(96f, 96f));
            var checkImage = checkGO.GetComponent<Image>();
            checkImage.sprite = checkSprite;
            checkImage.color = Color.white;
            checkImage.raycastTarget = false;
            checkGO.SetActive(false);

            var crossGO = new GameObject("CrossMark", typeof(RectTransform), typeof(Image));
            crossGO.transform.SetParent(badgeTransform, false);
            SetCenteredRect(crossGO, new Vector2(96f, 96f));
            var crossImage = crossGO.GetComponent<Image>();
            crossImage.sprite = crossSprite;
            crossImage.color = Color.white;
            crossImage.raycastTarget = false;
            crossGO.SetActive(false);

            refs.FeedbackCheckMark = checkGO;
            refs.FeedbackCrossMark = crossGO;
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " CheckMark + CrossMark (re)built under FeedbackIconBadge and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Loads a previously baked PNG, or paints and saves a new one. `paint` receives
        /// a blank RGBA32 texture and must call Apply() - see PaintBadge.</summary>
        private static Sprite LoadOrBakeSprite(string path, Action<Texture2D> paint)
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
                paint(tex);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>
        /// One circle + soft drop shadow + top-lit gradient + darker rim + a white tick or cross
        /// with rounded stroke ends, all per-pixel - see class comment for why this is baked
        /// rather than composed from UI rects.
        /// </summary>
        private static void PaintBadge(Texture2D tex, Color baseColor, bool isCheck)
        {
            int size = tex.width;
            var center = new Vector2(size / 2f, size / 2f);
            float radius = size * 0.40f;

            var shadowCenter = center + new Vector2(0f, -size * 0.035f);
            float shadowRadius = radius * 1.08f;

            Color rim = baseColor * 0.65f; rim.a = 1f;
            Color light = Color.Lerp(baseColor, Color.white, 0.22f);
            Color dark = Color.Lerp(baseColor, Color.black, 0.18f);

            Vector2[] markSegA, markSegB; // one pair of endpoints per stroke
            float markThickness = size * 0.11f;
            if (isCheck)
            {
                markSegA = new[] { center + new Vector2(-size * 0.20f, size * 0.01f), center + new Vector2(-size * 0.05f, -size * 0.14f) };
                markSegB = new[] { center + new Vector2(-size * 0.05f, -size * 0.14f), center + new Vector2(size * 0.23f, size * 0.16f) };
            }
            else
            {
                float d = size * 0.15f;
                markSegA = new[] { center + new Vector2(-d, d), center + new Vector2(d, -d) };
                markSegB = new[] { center + new Vector2(-d, -d), center + new Vector2(d, d) };
            }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);

                    float distShadow = Vector2.Distance(p, shadowCenter);
                    float shadowAlpha = Smooth01(shadowRadius + size * 0.06f, shadowRadius - size * 0.02f, distShadow) * 0.30f;

                    float dist = Vector2.Distance(p, center);
                    float circleAlpha = Smooth01(radius + 1.2f, radius - 1.2f, dist);

                    // Top-lit vertical gradient (Texture2D y=0 is the BOTTOM row).
                    float t = Mathf.Clamp01((p.y - (center.y - radius)) / (2f * radius));
                    Color fill = Color.Lerp(dark, light, t);

                    float rimT = Smooth01(radius - size * 0.05f, radius, dist);
                    fill = Color.Lerp(fill, rim, rimT * 0.55f);

                    Color outColor = fill; outColor.a = 1f;
                    float outAlpha = circleAlpha;
                    if (shadowAlpha > outAlpha)
                    {
                        outColor = Color.Lerp(Color.black, outColor, outAlpha);
                        outAlpha = Mathf.Max(outAlpha, shadowAlpha);
                    }

                    // Clamped by circleAlpha so the mark can never paint as a stray white smear
                    // outside the badge itself.
                    float markDist = Mathf.Min(SegDist(p, markSegA[0], markSegA[1]), SegDist(p, markSegB[0], markSegB[1]));
                    float markAlpha = Smooth01(markThickness * 0.5f + 1.2f, markThickness * 0.5f - 1.2f, markDist) * circleAlpha;
                    if (markAlpha > 0f)
                    {
                        outColor = Color.Lerp(outColor, Color.white, markAlpha);
                        outAlpha = Mathf.Max(outAlpha, markAlpha);
                    }

                    tex.SetPixel(x, y, new Color(outColor.r, outColor.g, outColor.b, outAlpha));
                }
            }

            tex.Apply();
        }

        /// <summary>Classic smoothstep, mapping x in [edge0,edge1] to [0,1] with a cubic ease -
        /// used both ways round (edge0 &gt; edge1 flips the ramp direction correctly).</summary>
        private static float Smooth01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Shortest distance from a point to a line SEGMENT (not an infinite line) - the
        /// clamp is what gives the stroke rounded ends instead of hard rectangular ones.</summary>
        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            Vector2 closest = a + ab * t;
            return Vector2.Distance(p, closest);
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
