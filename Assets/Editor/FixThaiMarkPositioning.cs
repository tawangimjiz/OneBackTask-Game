using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Fixes Thai combining-mark stacking (an upper vowel followed by a tone mark - e.g. the
    /// "ี" + "้" in "บี้" - rendering overlapped/misplaced instead of stacked) across every
    /// Sarabun-set TMP_Text in the shipped scene.
    ///
    /// ROOT CAUSE, found by reading com.unity.ugui's TMP_Text.cs "Handle Diacritical Marks"
    /// region: TextMeshPro DOES support real GPOS mark-to-base and mark-to-mark positioning
    /// (TMP_FontFeatureTable.MarkToBaseAdjustmentRecords / MarkToMarkAdjustmentRecords), but two
    /// things were both off for this project's "Sarabun SDF" font asset:
    ///
    ///   1. The font asset was created with font-feature import OFF
    ///      (m_CreationSettings.includeFontFeatures: 0), so its Mark-to-Base/Mark-to-Mark tables
    ///      are empty even though the source Sarabun-Regular.ttf carries real OpenType GPOS
    ///      anchor data for exactly this - which is why the same text renders correctly in a
    ///      browser (Sarabun's own web CSS) but not through TMP's SDF path.
    ///   2. Even a populated table is inert unless the TMP_Text COMPONENT has the "mark" and
    ///      "mkmk" OpenType feature tags active (m_ActiveFontFeatures) - every label in
    ///      MainGame.unity ships with this empty.
    ///
    /// This imports the real GPOS records from the source .ttf into the existing STATIC font
    /// asset via TMP_FontAsset.ImportFontFeatures() (internal - the same call the Font Asset
    /// Creator's "Update Atlas Texture" button makes; invoked here via reflection since this
    /// project cannot add InternalsVisibleTo to a third-party Unity package), then turns on
    /// mark/mkmk on every TextMeshProUGUI in the shipped scene - every one of them can show Thai
    /// text (spec 8.6: Thai-only UI), so there is no subset to cherry-pick.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.FixThaiMarkPositioning.Run -logFile &lt;log&gt;
    ///
    /// Deliberately NOT run with -nographics: the verification step renders a real RenderTexture
    /// screenshot of the fixed text, which needs an actual graphics device.
    ///
    /// ONEBACK_MARK_FIX_SCREENSHOT env var, if set, is where the verification PNG is written.
    ///
    /// Exit code 0 on success, 1 on a verification failure, 2 on an unhandled exception - so a
    /// shell can tell without parsing the log.
    /// </summary>
    public static class FixThaiMarkPositioning
    {
        private const string Tag = "[ThaiMarkFix]";
        private const string FontAssetPath = "Assets/Resources/Fonts/Sarabun SDF.asset";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";

        [MenuItem("OneBack/Fix Thai Mark Positioning")]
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
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (font == null)
            {
                Debug.LogError(Tag + " could not load font asset at " + FontAssetPath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            int pairsBefore = font.fontFeatureTable.glyphPairAdjustmentRecords.Count;
            int markToBaseBefore = font.fontFeatureTable.MarkToBaseAdjustmentRecords.Count;
            int markToMarkBefore = font.fontFeatureTable.MarkToMarkAdjustmentRecords.Count;
            Debug.Log(Tag + $" before: pairs={pairsBefore} markToBase={markToBaseBefore} " +
                      $"markToMark={markToMarkBefore}");

            var importMethod = typeof(TMP_FontAsset).GetMethod("ImportFontFeatures",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (importMethod == null)
            {
                Debug.LogError(Tag + " TMP_FontAsset.ImportFontFeatures not found by reflection " +
                                "- the installed TMP package's internal API changed.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            importMethod.Invoke(font, null);

            int pairsAfter = font.fontFeatureTable.glyphPairAdjustmentRecords.Count;
            int markToBaseAfter = font.fontFeatureTable.MarkToBaseAdjustmentRecords.Count;
            int markToMarkAfter = font.fontFeatureTable.MarkToMarkAdjustmentRecords.Count;
            Debug.Log(Tag + $" after:  pairs={pairsAfter} markToBase={markToBaseAfter} " +
                      $"markToMark={markToMarkAfter}");

            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();

            if (markToBaseAfter == 0 && markToMarkAfter == 0)
            {
                Debug.LogError(Tag + " ImportFontFeatures produced no mark records - either the " +
                                "source .ttf could not be loaded, or this Unity version's TextCore " +
                                "does not support GPOS mark features (needs " +
                                "TEXTCORE_FONT_ENGINE_1_5_OR_NEWER).");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var texts = Resources.FindObjectsOfTypeAll<TMP_Text>()
                .Where(t => t.gameObject.scene == scene)
                .ToArray();

            int changed = 0;
            foreach (var t in texts)
            {
                var features = new List<OTL_FeatureTag>(t.fontFeatures);
                bool addedMark = !features.Contains(OTL_FeatureTag.mark);
                bool addedMkmk = !features.Contains(OTL_FeatureTag.mkmk);
                if (addedMark) features.Add(OTL_FeatureTag.mark);
                if (addedMkmk) features.Add(OTL_FeatureTag.mkmk);
                if (addedMark || addedMkmk)
                {
                    t.fontFeatures = features;
                    EditorUtility.SetDirty(t);
                    changed++;
                }
            }
            Debug.Log(Tag + $" enabled mark/mkmk on {changed}/{texts.Length} TMP_Text components " +
                      "in " + ScenePath);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            RenderVerificationScreenshot(font);

            Debug.Log(Tag + " done");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// Renders every known problem word (the upper-vowel+tone-mark pairs that actually occur
        /// in Strings.cs / MascotDialogueStrings.cs, per the scan that found this bug) at a large
        /// size to a PNG, so the fix can be checked by eye against a real render instead of trusted
        /// blind. A fresh scene, not the live one: MainGame.unity's UI is Screen Space Overlay,
        /// which a Camera-based RenderTexture capture cannot see at all - this builds a throwaway
        /// Screen Space - Camera canvas instead, purely for the screenshot.
        /// </summary>
        private static void RenderVerificationScreenshot(TMP_FontAsset font)
        {
            string outPath = System.Environment.GetEnvironmentVariable("ONEBACK_MARK_FIX_SCREENSHOT");
            if (string.IsNullOrWhiteSpace(outPath))
            {
                Debug.Log(Tag + " ONEBACK_MARK_FIX_SCREENSHOT not set, skipping verification render.");
                return;
            }

            string[] words =
            {
                "ดอบบี้", "ที่", "นี้", "เริ่ม", "ครั้ง", "ขึ้น", "เมื่อ", "ชื่อ", "เพิ่ง", "ยี่สิบ",
                "พลิกกลับ", "ระวังนะ",
            };

            var cameraGO = new GameObject("ThaiMarkFix_Camera");
            var camera = cameraGO.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.1f, 0.1f, 0.12f, 1f);
            camera.orthographic = true;

            int width = 900, height = 700;
            var rt = new RenderTexture(width, height, 24);
            camera.targetTexture = rt;

            var canvasGO = new GameObject("ThaiMarkFix_Canvas");
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var canvasRect = canvasGO.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(width, height);

            var textGO = new GameObject("ThaiMarkFix_Text");
            textGO.transform.SetParent(canvasGO.transform, false);
            var text = textGO.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = 48;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.lineSpacing = 40;
            text.text = string.Join("    ", words);
            var textRect = textGO.GetComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0, 0);
            textRect.anchorMax = new Vector2(1, 1);
            textRect.offsetMin = new Vector2(20, 20);
            textRect.offsetMax = new Vector2(-20, -20);

            var features = new List<OTL_FeatureTag> { OTL_FeatureTag.mark, OTL_FeatureTag.mkmk };
            text.fontFeatures = features;

            canvas.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            text.ForceMeshUpdate();

            camera.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;

            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log(Tag + " verification screenshot written to " + outPath);

            camera.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(cameraGO);
            Object.DestroyImmediate(canvasGO);
        }
    }
}
