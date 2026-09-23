using System.Linq;
using OneBack.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Removes the Home screen's old "เริ่ม" start button (BuildMainGameScene's "ContinueButton",
    /// formerly ScreenRefs.InstructionsButton - the field itself is deleted from ScreenRefs.cs in
    /// the same change). The tier picker now both sets the tier and releases the Home gate on its
    /// own (SessionController.OnTierButtonPressed), so this screen has no separate "start" control
    /// left to remove ScreenRefs' reference to before deleting the GameObject.
    ///
    /// Same reasoning as AddSkipUI/AddHomeScreenUI for doing this via a script rather than
    /// hand-edited YAML: Unity owns the GameObject's fileID and every cross-reference to it: a
    /// button destroyed by hand-editing YAML risks leaving a dangling m_OnClick target or a stray
    /// GUID reference behind.
    ///
    /// Run headless:
    ///   Unity.exe -batchmode -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.RemoveHomeStartButton.Run -logFile &lt;log&gt;
    /// </summary>
    public static class RemoveHomeStartButton
    {
        private const string Tag = "[RemoveHomeStartButton]";
        private const string ScenePath = "Assets/Scenes/MainGame.unity";
        private const string ButtonName = "ContinueButton";

        [MenuItem("OneBack/Remove Home Start Button")]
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

            var button = refs.InstructionsScreen.transform.Find(ButtonName);
            if (button == null)
            {
                Debug.Log(Tag + " no '" + ButtonName + "' child under InstructionsScreen; " +
                           "already removed, nothing to do.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }

            Object.DestroyImmediate(button.gameObject);
            EditorUtility.SetDirty(refs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(Tag + " removed '" + ButtonName + "' from InstructionsScreen.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void Fail(string message)
        {
            Debug.LogError(Tag + " " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
