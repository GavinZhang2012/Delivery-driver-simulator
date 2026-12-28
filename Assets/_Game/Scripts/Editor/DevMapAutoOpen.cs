using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Pressing Play always starts the Dev Map, even from an empty "Untitled" scene. If the Dev Map
    /// doesn't exist yet it's generated once automatically, and the editor opens it on start-up.
    /// [InitializeOnLoad] = runs whenever the editor loads/recompiles (Godot: an EditorPlugin's _enter_tree).
    /// Turn the Play behaviour off with Delivery Driver > Play From Dev Map.
    /// </summary>
    [InitializeOnLoad]
    public static class DevMapAutoOpen
    {
        private const string PrefKey = "DeliveryDriver.PlayFromDevMap";
        private const string MenuPath = "Delivery Driver/Play From Dev Map";

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        static DevMapAutoOpen() => EditorApplication.delayCall += Apply;

        private static void Apply()
        {
            if (UnityEngine.Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;

            Scene active = SceneManager.GetActiveScene();
            bool blankOrMissing = string.IsNullOrEmpty(active.path) || !System.IO.File.Exists(active.path);

            if (!DevMapBuilder.IsUpToDate)
            {
                if (active.isDirty && !blankOrMissing) return;   // Never throw away unsaved work.
                bool missing = AssetDatabase.LoadAssetAtPath<SceneAsset>(DevMapBuilder.ScenePath) == null;
                UnityEngine.Debug.Log(missing
                    ? "[DeliveryDriver] Dev Map not found: generating it (Delivery Driver > Build Dev Map)."
                    : $"[DeliveryDriver] Dev Map generator updated (v{DevMapBuilder.Version}): regenerating the chunks and scene.");
                DevMapBuilder.Build();
            }

            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(DevMapBuilder.ScenePath);
            EditorSceneManager.playModeStartScene = Enabled ? scene : null;

            active = SceneManager.GetActiveScene();
            if (scene != null && active.path != DevMapBuilder.ScenePath && (string.IsNullOrEmpty(active.path) || !System.IO.File.Exists(active.path)) && !active.isDirty)
                EditorSceneManager.OpenScene(DevMapBuilder.ScenePath);
        }

        [MenuItem("Delivery Driver/Open Dev Map", priority = 0)]
        private static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(DevMapBuilder.ScenePath);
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
