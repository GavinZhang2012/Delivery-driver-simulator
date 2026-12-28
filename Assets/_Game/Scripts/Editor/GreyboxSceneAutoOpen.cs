using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Makes pressing Play always start the greybox runner, even from an empty "Untitled" scene,
    /// and opens that scene when the editor starts on an empty one.
    /// [InitializeOnLoad] = runs whenever the editor loads/recompiles (Godot: an EditorPlugin's _enter_tree).
    /// Turn off with Delivery Driver > Play From Greybox Scene.
    /// </summary>
    [InitializeOnLoad]
    public static class GreyboxSceneAutoOpen
    {
        private const string ScenePath = "Assets/_Game/Scenes/Greybox_Runner.unity";
        private const string PrefKey = "DeliveryDriver.PlayFromGreybox";
        private const string MenuPath = "Delivery Driver/Play From Greybox Scene";

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        static GreyboxSceneAutoOpen() => EditorApplication.delayCall += Apply;

        private static void Apply()
        {
            if (UnityEngine.Application.isBatchMode) return;
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            EditorSceneManager.playModeStartScene = Enabled ? scene : null;

            // Editor opened on a blank Untitled scene: show the greybox instead.
            Scene active = SceneManager.GetActiveScene();
            if (scene != null && string.IsNullOrEmpty(active.path) && !active.isDirty && !EditorApplication.isPlayingOrWillChangePlaymode)
                EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Delivery Driver/Open Greybox Scene", priority = 0)]
        private static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem(MenuPath, priority = 1)]
        private static void Toggle()
        {
            Enabled = !Enabled;
            Apply();
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }
    }
}
