using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// EDITOR-ONLY: the Tenkoku Dynamic Sky package was removed from the project. This takes what is left of it out of
/// any open scene (the "Tenkoku DynamicSky" object, now a missing prefab) and puts the URP_Sky skybox back if the
/// scene's skybox was Tenkoku's. Runs by itself when scripts reload and when a scene is opened; then save the scene.
/// Also: Abyssal Garden > Remove Tenkoku Leftovers.
/// </summary>
[InitializeOnLoad]
public static class TenkokuCleanup
{
    const string SkyName = "Tenkoku DynamicSky";
    const string UrpSkyPath = "Assets/DeepOcean/URP/Materials/URP_Sky.mat";

    static TenkokuCleanup()
    {
        EditorApplication.delayCall += CleanOpenScenes;
        EditorSceneManager.sceneOpened += (scene, mode) => Clean(scene);
    }

    [MenuItem("Abyssal Garden/Remove Tenkoku Leftovers")]
    static void CleanOpenScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        for (int i = 0; i < SceneManager.sceneCount; i++) Clean(SceneManager.GetSceneAt(i));
    }

    static void Clean(Scene scene)
    {
        if (!scene.isLoaded || EditorApplication.isPlayingOrWillChangePlaymode) return;
        bool changed = false;
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.name != SkyName) continue;
            Object.DestroyImmediate(go);   // the root of a (missing) prefab instance can be deleted as a whole
            changed = true;
        }
        // the skybox was Tenkoku's sky material: back to the project's own URP sky
        var cur = RenderSettings.skybox;
        if (scene == SceneManager.GetActiveScene() && (cur == null || AssetDatabase.GetAssetPath(cur).Contains("TENKOKU")))
        {
            var sky = AssetDatabase.LoadAssetAtPath<Material>(UrpSkyPath);
            if (sky != null) { RenderSettings.skybox = sky; changed = true; }
        }
        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Tenkoku removed] Cleaned '{scene.name}' (sky object removed, URP_Sky skybox). Save the scene (Ctrl+S).");
        }
    }
}
