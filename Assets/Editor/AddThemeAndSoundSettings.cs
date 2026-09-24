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
    /// Wires up light/dark theming and the Home screen's two setting toggles:
    ///   1. Renames InstructionsScreen's existing "HomeBackground" rect to "ThemeBackground" (the
    ///      name ThemeApplier looks for on every screen) and adds the same rect, first sibling, to
    ///      the five screens that never had one - BootScreen, ReadyScreen, TrialScreen,
    ///      SummaryScreen, ErrorScreen. Non-interactive (raycastTarget off): purely a background
    ///      fill, first/bottom in the sibling order, so nothing needs to click through it.
    ///   2. Adds ThemeToggleButton and SoundToggleButton to Home, below the tier picker + how-to-
    ///      play button, styled identically to them (same normal/highlighted/pressed ColorBlock as
    ///      StyleHomeButtons.cs - duplicated here rather than shared, since these are one-time
    ///      scene-authoring scripts, not runtime code).
    ///
    /// Same reasoning as every other Add*/Restyle*/Style* script in this folder for doing this via
    /// a script rather than hand-edited YAML: reliable font-asset, anchor and cross-reference
    /// wiring, and here, finding "ThemeBackground" by NAME rather than by a new ScreenRefs field
    /// per screen (ThemeApplier reads it that way - see its own comment).
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddThemeAndSoundSettings.Run -logFile &lt;log&gt;
    /// </summary>
    public static class AddThemeAndSoundSettings
    {
        private const string Tag = "[AddThemeAndSoundSettings]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string FontPath = "Fonts/Sarabun SDF";
        private const string BackgroundName = "ThemeBackground";

        private static readonly Color ButtonNormal = new Color(0.20f, 0.20f, 0.26f, 0.92f);
        private static readonly Color ButtonHighlighted = new Color(0.32f, 0.32f, 0.42f, 0.95f);
        private static readonly Color ButtonPressed = new Color(0.14f, 0.14f, 0.18f, 1f);
        private const float FadeDuration = 0.1f;

        [MenuItem("OneBack/Add Theme And Sound Settings")]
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

            var font = Resources.Load<TMP_FontAsset>(FontPath);
            if (font == null) { Fail("could not load font asset at Resources/" + FontPath); return; }

            EnsureBackground(refs.InstructionsScreen, renameFrom: "HomeBackground");
            EnsureBackground(refs.BootScreen);
            EnsureBackground(refs.ReadyScreen);
            EnsureBackground(refs.TrialScreen);
            EnsureBackground(refs.SummaryScreen);
            EnsureBackground(refs.ErrorScreen);

            if (refs.ThemeToggleButton == null || refs.SoundToggleButton == null)
            {
                var parent = refs.InstructionsScreen.transform;
                var theme = CreateSettingButton(parent, "ThemeToggleButton",
                    new Vector2(0.30f, 0.14f), new Vector2(0.49f, 0.20f), font);
                var sound = CreateSettingButton(parent, "SoundToggleButton",
                    new Vector2(0.51f, 0.14f), new Vector2(0.70f, 0.20f), font);

                refs.ThemeToggleButton = theme;
                refs.SoundToggleButton = sound;
            }

            EditorUtility.SetDirty(refs);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " theme backgrounds + settings buttons wired.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void EnsureBackground(GameObject screen, string renameFrom = null)
        {
            if (screen == null) return;

            var existing = screen.transform.Find(BackgroundName);
            if (existing != null) return;

            if (renameFrom != null)
            {
                var old = screen.transform.Find(renameFrom);
                if (old != null)
                {
                    old.gameObject.name = BackgroundName;
                    return;
                }
            }

            var go = new GameObject(BackgroundName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(screen.transform, false);
            SetRect(go.transform, Vector2.zero, Vector2.one);
            var image = go.GetComponent<Image>();
            image.color = Color.black; // ThemeApplier repaints this immediately at boot.
            image.raycastTarget = false;
            go.transform.SetAsFirstSibling();
        }

        private static Button CreateSettingButton(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            SetRect(go.transform, anchorMin, anchorMax);

            var image = go.GetComponent<Image>();
            image.color = Color.white; // Button's own ColorBlock is authoritative - see StyleHomeButtons.

            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = ButtonNormal;
            colors.highlightedColor = ButtonHighlighted;
            colors.pressedColor = ButtonPressed;
            colors.selectedColor = ButtonNormal;
            colors.fadeDuration = FadeDuration;
            button.colors = colors;

            var labelGO = new GameObject("Label", typeof(RectTransform));
            labelGO.transform.SetParent(go.transform, false);
            SetRect(labelGO.transform, Vector2.zero, Vector2.one);
            var label = labelGO.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = string.Empty; // SessionController.UpdateSettingsButtonLabels fills this in.
            label.fontSize = 24f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.lineSpacing = 25f;

            return button;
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
