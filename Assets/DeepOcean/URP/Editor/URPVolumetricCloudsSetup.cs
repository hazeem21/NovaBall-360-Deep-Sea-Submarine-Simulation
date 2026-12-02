using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > Add Moving Clouds
///
/// 1. Makes the material Assets/DeepOcean/URP/Materials/URPVolumetricClouds.mat with the URP cloud shader,
///    copying the look from the imported Assets/VolClouds/Material/VolClouds.mat (which can't draw in URP).
/// 2. Adds a "Volumetric Clouds" object to the open scene with URPVolumetricClouds (drifting with the wind).
/// The imported VolClouds files are not changed. Undo with Ctrl+Z.
/// </summary>
public static class URPVolumetricCloudsSetup
{
    const string ShaderName = "DeepOcean/URP Volumetric Clouds";
    const string MaterialPath = "Assets/DeepOcean/URP/Materials/URPVolumetricClouds.mat";
    const string ImportedMaterialPath = "Assets/VolClouds/Material/VolClouds.mat";

    static readonly string[] CopiedFloats =
    {
        "_CloudScale", "_CloudDistance", "_CloudSubtract", "_CloudScattering", "_CloudHeightScatter",
        "_CloudAlpha", "_CloudHardness", "_CloudBrightness", "_SunGlare",
    };

    [MenuItem("Tools/Deep Ocean/Add Moving Clouds")]
    static void Add()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Moving Clouds", "Stop Play mode first: anything added while playing is thrown away when you stop.", "OK");
            return;
        }

        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            EditorUtility.DisplayDialog("Moving Clouds", $"Could not find the shader '{ShaderName}'. Wait for Unity to finish compiling and try again.", "OK");
            return;
        }

        // ---------- 1. material ----------
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "URPVolumetricClouds" };
            Material imported = AssetDatabase.LoadAssetAtPath<Material>(ImportedMaterialPath);
            if (imported != null)
            {
                foreach (string p in CopiedFloats)
                    if (imported.HasProperty(p)) mat.SetFloat(p, imported.GetFloat(p));
                if (imported.HasProperty("_CloudColor")) mat.SetColor("_CloudColor", imported.GetColor("_CloudColor"));
            }
            AssetDatabase.CreateAsset(mat, MaterialPath);
            AssetDatabase.SaveAssets();
        }
        else if (mat.shader != shader) mat.shader = shader;

        // ---------- 2. the cloud object ----------
        URPVolumetricClouds clouds = Object.FindFirstObjectByType<URPVolumetricClouds>();
        if (clouds == null)
        {
            var go = new GameObject("Volumetric Clouds");
            Undo.RegisterCreatedObjectUndo(go, "Add Moving Clouds");
            clouds = go.AddComponent<URPVolumetricClouds>();
        }
        else Undo.RecordObject(clouds, "Add Moving Clouds");

        clouds.cloudMaterial = mat;
        clouds.GetComponent<MeshRenderer>().sharedMaterial = mat;
        EditorUtility.SetDirty(clouds);
        EditorSceneManager.MarkSceneDirty(clouds.gameObject.scene);
        Selection.activeGameObject = clouds.gameObject;

        EditorUtility.DisplayDialog("Moving Clouds",
            "Added 'Volumetric Clouds' to the scene.\n\n" +
            "On the object: cloud height, Wind Speed, Wind Direction and Shape Change Speed.\n" +
            "On the material (URPVolumetricClouds): amount (Subtract), Density, Brightness, and Max Steps / Noise Detail " +
            "for speed (lower them for the Quest).\n\nSave the scene to keep it (Ctrl+S).", "OK");
    }
}
