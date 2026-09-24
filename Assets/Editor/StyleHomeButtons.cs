using System.Linq;
using OneBack.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Gives the Home screen's four buttons (the three tier buttons + How to Play) one shared
    /// look and native hover/press feedback.
    ///
    /// Two things this fixes:
    ///   1. The tier buttons no longer look different from each other. SessionController used to
    ///      repaint whichever tier matched _context.Config.Tier a highlighted orange on every
    ///      Home show, which defaulted TierEasyButton (tier 1) to look different from the other
    ///      two - a leftover from the old "pick a tier, then press Start" design. Tier buttons are
    ///      instant-action now (a tap leaves Home immediately), so there is nothing left to
    ///      highlight; SessionController.OnTierButtonPressed no longer touches button color at
    ///      all, and every button here gets the exact same base color.
    ///   2. Hover/press now visibly changes color. Each button's own Image.color is reset to
    ///      white so it stops fighting Unity's built-in Selectable ColorTint transition, and that
    ///      transition's ColorBlock is set explicitly (normal/highlighted/pressed/selected) - the
    ///      native, zero-script way uGUI already provides for this, rather than hand-rolling
    ///      IPointerEnter/Exit handlers.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.StyleHomeButtons.Run -logFile &lt;log&gt;
    /// </summary>
    public static class StyleHomeButtons
    {
        private const string Tag = "[StyleHomeButtons]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";

        private static readonly Color Normal = new Color(0.20f, 0.20f, 0.26f, 0.92f);
        private static readonly Color Highlighted = new Color(0.32f, 0.32f, 0.42f, 0.95f);
        private static readonly Color Pressed = new Color(0.14f, 0.14f, 0.18f, 1f);
        private const float FadeDuration = 0.1f;

        [MenuItem("OneBack/Style Home Buttons")]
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

            Button[] buttons =
            {
                refs.TierEasyButton, refs.TierMediumButton, refs.TierHardButton, refs.HowToPlayButton
            };

            if (buttons.Any(b => b == null))
            {
                Fail("Home's tier picker / how-to-play button is not wired yet - run " +
                     "OneBack.EditorTools.AddHomeScreenUI.Run first.");
                return;
            }

            foreach (var button in buttons)
                StyleButton(button);

            EditorUtility.SetDirty(refs);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " styled " + buttons.Length + " Home buttons with shared color + hover feedback.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void StyleButton(Button button)
        {
            var image = button.GetComponent<Image>();
            if (image != null) image.color = Color.white;

            var colors = button.colors;
            colors.normalColor = Normal;
            colors.highlightedColor = Highlighted;
            colors.pressedColor = Pressed;
            colors.selectedColor = Normal;
            colors.fadeDuration = FadeDuration;
            button.colors = colors;
        }

        private static void Fail(string message)
        {
            Debug.LogError(Tag + " " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
