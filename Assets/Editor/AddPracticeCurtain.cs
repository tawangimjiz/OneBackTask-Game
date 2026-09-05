using System.Linq;
using OneBack.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Adds ScreenRefs.PracticeCurtain to the shipped scene: an opaque, raycast-blocking panel that
    /// PracticeNarrator shows for the duration of Dobby's narration during the 4 practice trials,
    /// covering DialogueBox's own footprint AND the sliver of PromptText's rect that pokes above it
    /// (PromptText: y 420-540 of 1600; DialogueBox: y 0-448 of 1600 - DialogueBox alone does not
    /// fully occlude it). Sized generously to 0-40% of screen height for margin against future text
    /// changes. Same reasoning as UpdateAdvanceIndicatorSprite for doing this via a script rather
    /// than hand-edited YAML: reliable sibling-index and cross-reference wiring.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.AddPracticeCurtain.Run -logFile &lt;log&gt;
    /// </summary>
    public static class AddPracticeCurtain
    {
        private const string Tag = "[AddPracticeCurtain]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";

        [MenuItem("OneBack/Add Practice Curtain")]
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
            if (refs == null)
            {
                Fail("no ScreenRefs found in " + ScenePath);
                return;
            }

            if (refs.PracticeCurtain != null)
            {
                Debug.Log(Tag + " PracticeCurtain already wired; nothing to do.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            if (refs.DialogueBox == null)
            {
                Fail("ScreenRefs.DialogueBox is not wired - cannot position the curtain relative to it.");
                return;
            }

            var dialogueBoxTransform = refs.DialogueBox.transform;
            var parent = dialogueBoxTransform.parent;
            if (parent == null)
            {
                Fail("DialogueBox has no parent to attach the curtain under.");
                return;
            }

            var curtainGO = new GameObject("PracticeCurtain", typeof(RectTransform), typeof(Image));
            curtainGO.transform.SetParent(parent, false);

            var rect = curtainGO.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0.4f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);

            var image = curtainGO.GetComponent<Image>();
            // Same hue as DialogueBox's own background, but FULLY opaque (a=1, not DialogueBox's
            // 0.92) - unlike the box, this exists specifically to hide bright white prompt/button
            // text underneath it, and even 8% bleed-through was visibly ghosting that text.
            image.color = new Color(0.08f, 0.08f, 0.1f, 1f);
            image.raycastTarget = true;

            // Right before DialogueBox: renders above ResponsePanel/PromptText (occluding them),
            // while DialogueBox stays the LAST sibling and renders on top of the curtain within
            // their shared footprint, so Dobby's own dialogue remains fully visible on top of it.
            curtainGO.transform.SetSiblingIndex(dialogueBoxTransform.GetSiblingIndex());

            curtainGO.SetActive(false);

            refs.PracticeCurtain = curtainGO;
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " PracticeCurtain added under " + parent.name + " and wired to ScreenRefs.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void Fail(string message)
        {
            Debug.LogError(Tag + " " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
