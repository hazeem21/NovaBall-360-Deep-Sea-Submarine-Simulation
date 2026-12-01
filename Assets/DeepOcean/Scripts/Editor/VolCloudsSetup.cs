using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY:  Abyssal Garden > Add Volumetric Clouds
///
/// Puts the LemonSpawn VolClouds into the open scene:
///   - makes the scene's own cloud material (Assets/DeepOcean/URP/Materials/VolClouds_Sky.mat) from the package's, with the
///     values of the package's example scene (its material alone has Subtract 0 = a fully overcast sky) and a little less
///     detail for VR,
///   - adds a "VolClouds_Sky" object with VolCloudsSky (the cloud sphere around the camera, lit by the scene's Sun).
/// Running it again keeps your material and just re-selects the object.
/// </summary>
public static class VolCloudsSetup
{
    const string ShaderName = "LemonSpawn/VolumetricClouds";
    const string SourceMat = "Assets/VolClouds/Material/VolClouds.mat";
    const string SceneMat = "Assets/DeepOcean/URP/Materials/VolClouds_Sky.mat";

    [MenuItem("Abyssal Garden/Add Volumetric Clouds")]
    static void Add()
    {
        var shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            EditorUtility.DisplayDialog("Volumetric clouds", "The VolClouds shader (" + ShaderName + ") was not found. Is the VolClouds package imported?", "OK");
            return;
        }

        var mat = AssetDatabase.LoadAssetAtPath<Material>(SceneMat);
        if (mat == null)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>(SourceMat);
            mat = src != null ? new Material(src) : new Material(shader);
            mat.shader = shader;
            // the example scene's settings (MainScene.cs), detail a bit lower for VR
            mat.SetVector("_H", new Vector4(500, 1500, 0, 0));
            mat.SetFloat("_CloudScale", 0.3f);
            mat.SetFloat("_CloudDistance", 0.03f);
            mat.SetFloat("_MaxDetail", 0.27f);
            mat.SetFloat("_CloudSubtract", 0.6f);
            mat.SetFloat("_CloudScattering", 1.5f);
            mat.SetFloat("_CloudHeightScatter", 1.75f);
            mat.SetFloat("_CloudAlpha", 0.6f);
            mat.SetFloat("_CloudHardness", 0.9f);
            mat.SetFloat("_CloudBrightness", 1.4f);
            mat.SetFloat("_SunGlare", 0.6f);
            mat.SetColor("_CloudColor", Color.white);
            mat.renderQueue = 3000;
            AssetDatabase.CreateAsset(mat, SceneMat);
            AssetDatabase.SaveAssets();
        }

        var sky = Object.FindFirstObjectByType<VolCloudsSky>(FindObjectsInactive.Include);
        if (sky == null)
        {
            var go = new GameObject("VolClouds_Sky");
            Undo.RegisterCreatedObjectUndo(go, "Add volumetric clouds");
            sky = go.AddComponent<VolCloudsSky>();
        }
        Undo.RecordObject(sky, "Volumetric clouds material");
        if (sky.cloudMaterial == null) sky.cloudMaterial = mat;
        if (sky.sun == null) sky.sun = RenderSettings.sun;
        EditorUtility.SetDirty(sky);

        EditorSceneManager.MarkSceneDirty(sky.gameObject.scene);
        Selection.activeGameObject = sky.gameObject;
        EditorUtility.DisplayDialog("Volumetric clouds",
            "Clouds added (object 'VolClouds_Sky'). They are in the sky above the sea and hidden while you are under water.\n\n" +
            "Change the clouds on the material VolClouds_Sky (Assets/DeepOcean/URP/Materials): Height, Scale, Subtract " +
            "(lower = more cloud), Density... Lower 'Max Detail' if the frame rate drops in VR.\n\nPress Ctrl+S to save the scene.", "OK");
    }
}
