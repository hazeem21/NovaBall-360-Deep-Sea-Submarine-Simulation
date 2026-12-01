using System;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using URP = UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > URP > Apply Abyssal Garden Look
///
/// Gives the sunlit part of the ocean the look of the "Abyssal Garden" WebGPU demo (MIT licence), rebuilt for URP:
///   1. adds the "Underwater Light" full-screen effect (caustics + god rays) to every URP renderer (PC + Mobile)
///   2. adds UnderwaterLightController to Ocean_Atmosphere_URP and connects the sun / ocean / atmosphere
///   3. teal / blue-green water colours for 0-200 m (the deeper zones are kept)
///   4. underwater post-processing: soft bloom, blue-green grade, vignette, a little film grain
///   5. a warm sun colour
///   6. marine snow around the submarine (your friend's MarineSnow script, with a URP particle material)
/// Running it again only fills in what is missing. Undo with Ctrl+Z (renderer changes are saved to the asset).
/// </summary>
public static class AbyssalLookTool
{
    const string MatFolder = "Assets/DeepOcean/URP/Materials";
    const string FeatureName = "Underwater Light (caustics + god rays)";

    [MenuItem("Tools/Deep Ocean/URP/Apply Abyssal Garden Look")]
    static void Apply()
    {
        if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
        {
            EditorUtility.DisplayDialog("Abyssal Look", "The project is not using URP.", "OK");
            return;
        }
        var atmosphere = Object.FindFirstObjectByType<URPOceanAtmosphere>();
        if (atmosphere == null)
        {
            EditorUtility.DisplayDialog("Abyssal Look", "Run Tools > Deep Ocean > URP > Set Up URP Ocean In This Scene first.", "OK");
            return;
        }

        // ---------- 1. Full-screen effect on every URP renderer ----------
        Shader shader = Shader.Find("DeepOcean/URP Underwater Light");
        if (shader == null) { Debug.LogError("[Abyssal Look] Shader 'DeepOcean/URP Underwater Light' not found."); return; }
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/UnderwaterLight.mat");
        if (mat == null)
        {
            mat = new Material(shader) { name = "UnderwaterLight" };
            AssetDatabase.CreateAsset(mat, MatFolder + "/UnderwaterLight.mat");
        }
        int renderersChanged = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null || HasFeature(data)) continue;
            AddFullScreenFeature(data, mat);
            renderersChanged++;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        // ---------- 2. Controller ----------
        var ctrl = atmosphere.GetComponent<UnderwaterLightController>();
        if (ctrl == null) ctrl = Undo.AddComponent<UnderwaterLightController>(atmosphere.gameObject);
        Undo.RecordObject(ctrl, "Underwater light");
        ctrl.atmosphere = atmosphere;
        ctrl.sun = atmosphere.sun;
        ctrl.ocean = atmosphere.ocean;

        // ---------- 3. Teal water for the sunlit zone ----------
        Undo.RecordObject(atmosphere, "Abyssal colours");
        SetLookColour(atmosphere, 0, new Color(0.07f, 0.42f, 0.47f));    // surface: clear blue-green
        SetLookColour(atmosphere, 1, new Color(0.05f, 0.33f, 0.40f));    // 50 m
        SetLookColour(atmosphere, 2, new Color(0.025f, 0.17f, 0.26f));   // 200 m: towards twilight blue

        // ---------- 4. Underwater post-processing ----------
        if (atmosphere.underwaterVolume != null && atmosphere.underwaterVolume.sharedProfile != null)
        {
            VolumeProfile p = atmosphere.underwaterVolume.sharedProfile;
            Undo.RecordObject(p, "Underwater grade");
            var bloom = GetOrAdd<URP.Bloom>(p);
            bloom.intensity.Override(0.6f); bloom.threshold.Override(0.95f); bloom.scatter.Override(0.75f);
            var colour = GetOrAdd<URP.ColorAdjustments>(p);
            colour.colorFilter.Override(new Color(0.82f, 1f, 0.96f));
            colour.contrast.Override(12f);
            colour.saturation.Override(-6f);
            var vignette = GetOrAdd<URP.Vignette>(p);
            vignette.intensity.Override(0.38f); vignette.smoothness.Override(0.45f); vignette.color.Override(new Color(0f, 0.05f, 0.08f));
            var grain = GetOrAdd<URP.FilmGrain>(p);
            grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.12f);
            EditorUtility.SetDirty(p);
        }

        // ---------- 5. Warm sun ----------
        if (atmosphere.sun != null)
        {
            Undo.RecordObject(atmosphere.sun, "Warm sun");
            atmosphere.sun.useColorTemperature = false;
            atmosphere.sun.color = new Color(1f, 0.94f, 0.85f);
        }

        // ---------- 6. Marine snow (friend's MarineSnow script) ----------
        string snowResult = AddMarineSnow();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(atmosphere.gameObject.scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = atmosphere.gameObject;
        Debug.Log($"[Abyssal Look] Applied. Underwater Light effect added to {renderersChanged} renderer(s). {snowResult}");
    }

    // ---------------------------------------------------------------------------------
    static bool HasFeature(ScriptableRendererData data)
    {
        foreach (var f in data.rendererFeatures)
            if (f != null && f.name == FeatureName) return true;
        return false;
    }

    /// <summary>Adds a Full Screen Pass Renderer Feature the same way the renderer's Inspector does.</summary>
    static void AddFullScreenFeature(ScriptableRendererData data, Material mat)
    {
        var feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
        feature.name = FeatureName;
        feature.passMaterial = mat;
        feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
        feature.requirements = ScriptableRenderPassInput.Depth;
        feature.fetchColorBuffer = true;

        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

        var so = new SerializedObject(data);
        var list = so.FindProperty("m_RendererFeatures");
        var map = so.FindProperty("m_RendererFeatureMap");
        list.arraySize++;
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(data);
    }

    static void SetLookColour(URPOceanAtmosphere a, int index, Color c)
    {
        if (a.depthLooks != null && index < a.depthLooks.Count) a.depthLooks[index].waterColour = c;
    }

    static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T existing)) { existing.active = true; return existing; }
        T component = profile.Add<T>(true);
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    /// <summary>Puts your friend's MarineSnow on Submarine_Rig with a URP particle material (lit by the headlights).</summary>
    static string AddMarineSnow()
    {
        Type snowType = null;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            snowType = asm.GetType("MarineSnow");
            if (snowType != null) break;
        }
        GameObject rig = GameObject.Find("Submarine_Rig");
        if (snowType == null || rig == null) return "Marine snow skipped (MarineSnow script or Submarine_Rig not found).";

        Material snowMat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/MarineSnow_URP.mat");
        if (snowMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Lit");
            if (s == null) return "Marine snow skipped (URP particle shader not found).";
            snowMat = new Material(s) { name = "MarineSnow_URP" };
            snowMat.SetColor("_BaseColor", new Color(0.85f, 0.88f, 0.85f));
            snowMat.SetFloat("_Smoothness", 0f);
            AssetDatabase.CreateAsset(snowMat, MatFolder + "/MarineSnow_URP.mat");
        }

        Component snow = rig.GetComponent(snowType);
        if (snow == null) snow = Undo.AddComponent(rig, snowType);
        var so = new SerializedObject(snow);
        var matProp = so.FindProperty("snowMaterial");
        if (matProp != null) { matProp.objectReferenceValue = snowMat; so.ApplyModifiedProperties(); }
        return "Marine snow added to Submarine_Rig.";
    }
}
