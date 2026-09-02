using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Replaces the tap-to-advance indicator's plain rectangle (an Image with no sprite, which UGUI
    /// renders as a solid quad) with a downward-pointing gray triangle, per the user's reference
    /// image. No triangle asset existed in the project, so this generates one procedurally - a
    /// filled isoceles triangle baked into a small PNG - rather than depending on external art.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.UpdateAdvanceIndicatorSprite.Run -logFile &lt;log&gt;
    /// </summary>
    public static class UpdateAdvanceIndicatorSprite
    {
        private const string Tag = "[AdvanceIndicatorSprite]";
        private const string SpritePath = "Assets/Resources/UI/AdvanceTriangle.png";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const int Size = 64;

        [MenuItem("OneBack/Update Advance Indicator To Triangle")]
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
            GenerateTriangleTexture();
            AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceUpdate);
            ConfigureAsSprite();

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            if (sprite == null)
            {
                Debug.LogError(Tag + " sprite failed to import at " + SpritePath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var image = Resources.FindObjectsOfTypeAll<Image>()
                .FirstOrDefault(i => i.gameObject.scene == scene && i.gameObject.name == "AdvanceIndicator");
            if (image == null)
            {
                Debug.LogError(Tag + " no Image named 'AdvanceIndicator' found in " + ScenePath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            image.sprite = sprite;
            image.color = new Color(0.5f, 0.5f, 0.5f, 1f); // flat mid-gray, matching the reference image
            image.preserveAspect = true;
            EditorUtility.SetDirty(image);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " AdvanceIndicator now uses " + SpritePath);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// A flat-shaded downward triangle: base spans the full top edge, apex at bottom-center.
        /// White fill with real alpha (not just a white square with a color tint) so the sprite's
        /// own silhouette is the triangle, independent of whatever tint color is applied to it.
        /// </summary>
        private static void GenerateTriangleTexture()
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var apex = new Vector2(Size / 2f, 0f);
            var baseLeft = new Vector2(0f, Size - 1);
            var baseRight = new Vector2(Size - 1, Size - 1);

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    bool inside = PointInTriangle(new Vector2(x + 0.5f, y + 0.5f), apex, baseLeft, baseRight);
                    tex.SetPixel(x, y, inside ? Color.white : new Color(1f, 1f, 1f, 0f));
                }
            }

            tex.Apply();

            Directory.CreateDirectory(Path.GetDirectoryName(SpritePath));
            File.WriteAllBytes(SpritePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Sign(Vector2 p1, Vector2 p2, Vector2 p3) =>
                (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);

            float d1 = Sign(p, a, b);
            float d2 = Sign(p, b, c);
            float d3 = Sign(p, c, a);

            bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
            bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(hasNeg && hasPos);
        }

        /// <summary>
        /// Renders the sprite as it will actually appear at runtime - gray-tinted, on a dark
        /// ground - to a PNG. The raw generated PNG is white-on-transparent (the tint is applied
        /// by the Image component, not baked in), which is invisible against a white background
        /// and useless for a by-eye check; this shows the real result instead.
        /// </summary>
        [MenuItem("OneBack/Render Advance Indicator Verification Screenshot")]
        public static void Verify()
        {
            string outPath = System.Environment.GetEnvironmentVariable("ONEBACK_INDICATOR_SCREENSHOT");
            if (string.IsNullOrWhiteSpace(outPath))
            {
                Debug.LogError(Tag + " ONEBACK_INDICATOR_SCREENSHOT not set.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            if (sprite == null)
            {
                Debug.LogError(Tag + " could not load sprite at " + SpritePath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var cameraGO = new GameObject("IndicatorVerify_Camera");
            var camera = cameraGO.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.1f, 0.1f, 0.12f, 1f);
            camera.orthographic = true;

            int width = 300, height = 300;
            var rt = new RenderTexture(width, height, 24);
            camera.targetTexture = rt;

            var canvasGO = new GameObject("IndicatorVerify_Canvas");
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            canvasGO.AddComponent<CanvasScaler>();
            canvasGO.GetComponent<RectTransform>().sizeDelta = new Vector2(width, height);

            var imageGO = new GameObject("IndicatorVerify_Image");
            imageGO.transform.SetParent(canvasGO.transform, false);
            var image = imageGO.AddComponent<Image>();
            image.sprite = sprite;
            image.color = new Color(0.5f, 0.5f, 0.5f, 1f);
            image.preserveAspect = true;
            var imageRect = imageGO.GetComponent<RectTransform>();
            imageRect.sizeDelta = new Vector2(180, 180);
            imageRect.anchoredPosition = Vector2.zero;

            Canvas.ForceUpdateCanvases();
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

            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void ConfigureAsSprite()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.SaveAndReimport();
        }
    }
}
