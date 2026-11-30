using System.IO;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using URP = UnityEngine.Rendering.Universal;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > URP > Set Up URP Ocean In This Scene
///
/// Run it AFTER switching the project to URP (see the guide). It:
///   1. turns on Depth Texture + Opaque Texture on the active URP Asset (the ocean shader needs both)
///   2. creates the ocean material and the "Ocean_URP" infinite ocean
///   3. creates a normal Global Volume (tonemapping + bloom) and an "Underwater" Volume
///   4. creates "Ocean_Atmosphere_URP" (underwater fog + five depth zones) and connects everything
///   5. gives the seabed terrain tiles a URP terrain material and the scene a URP sky
///   6. sets URP-friendly brightness for the sun and the submarine lights
///   7. switches OFF (does not delete) the HDRP-only objects: Ocean_Surface, Underwater Volume,
///      the HDRP "Volume Profile" and the HDRP Ocean Zone Manager
/// Running it again only fills in what is missing. Undo with Ctrl+Z.
/// </summary>
public static class URPOceanSetupTool
{
    const string Folder = "Assets/DeepOcean/URP";
    const string MaterialFolder = Folder + "/Materials";
    const string ProfileFolder = Folder + "/Profiles";

    [MenuItem("Tools/Deep Ocean/URP/Set Up URP Ocean In This Scene")]
    static void SetUp()
    {
        var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urpAsset == null)
        {
            EditorUtility.DisplayDialog("URP Ocean",
                "The project is not using URP yet.\n\nFirst do 'Part B – Switch the project to URP' in the guide " +
                "(Graphics + Quality settings -> PC_RPAsset), then run this tool again.", "OK");
            return;
        }

        EnsureFolder(MaterialFolder);
        EnsureFolder(ProfileFolder);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        // ---------- 1. URP Asset: depth + opaque textures ----------
        Undo.RecordObject(urpAsset, "URP textures");
        urpAsset.supportsCameraDepthTexture = true;
        urpAsset.supportsCameraOpaqueTexture = true;
        EditorUtility.SetDirty(urpAsset);

        // ---------- 2. Ocean ----------
        Material oceanMat = LoadOrCreateMaterial(MaterialFolder + "/URPOcean.mat", "DeepOcean/URP Ocean");
        var ocean = Object.FindFirstObjectByType<URPOcean>();
        if (ocean == null)
        {
            var go = new GameObject("Ocean_URP");
            Undo.RegisterCreatedObjectUndo(go, "Ocean_URP");
            ocean = go.AddComponent<URPOcean>();
        }
        ocean.oceanMaterial = oceanMat;
        var scale = FindScaleSettings();
        ocean.transform.position = new Vector3(0f, scale != null ? scale.surfaceY : 0f, 0f);

        // ---------- 3. Volumes ----------
        Volume globalVolume = FindOrCreateVolume("URP_Global_Volume", 0f, 1f);
        if (globalVolume.sharedProfile == null)
        {
            var profile = CreateProfile(ProfileFolder + "/URP_Global_Profile.asset");
            var tone = AddToProfile<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = AddToProfile<URP.Bloom>(profile);
            bloom.intensity.Override(0.3f);
            globalVolume.sharedProfile = profile;
        }

        Volume underwaterVolume = FindOrCreateVolume("URP_Underwater_Volume", 10f, 0f);
        if (underwaterVolume.sharedProfile == null)
        {
            var profile = CreateProfile(ProfileFolder + "/URP_Underwater_Profile.asset");
            var colour = AddToProfile<URP.ColorAdjustments>(profile);
            colour.colorFilter.Override(new Color(0.65f, 0.88f, 1f));
            colour.contrast.Override(8f);
            colour.saturation.Override(-10f);
            var vignette = AddToProfile<URP.Vignette>(profile);
            vignette.intensity.Override(0.35f);
            vignette.color.Override(new Color(0f, 0.05f, 0.1f));
            underwaterVolume.sharedProfile = profile;
        }
        AssetDatabase.SaveAssets();

        // ---------- 4. Atmosphere (underwater + zones) ----------
        var atmosphere = Object.FindFirstObjectByType<URPOceanAtmosphere>();
        if (atmosphere == null)
        {
            var go = new GameObject("Ocean_Atmosphere_URP");
            Undo.RegisterCreatedObjectUndo(go, "Ocean_Atmosphere_URP");
            atmosphere = go.AddComponent<URPOceanAtmosphere>();
        }
        Undo.RecordObject(atmosphere, "Atmosphere refs");
        atmosphere.scaleSettings = scale;
        atmosphere.ocean = ocean;
        atmosphere.underwaterVolume = underwaterVolume;
        GameObject rig = GameObject.Find("Submarine_Rig");
        if (rig != null) atmosphere.depthSource = rig.transform;
        atmosphere.sun = FindSun();

        // ---------- 5. Terrain + sky ----------
        Material terrainMat = LoadOrCreateMaterial("Assets/DeepOcean/Materials/Terrain/OceanTerrain_URP.mat", "Universal Render Pipeline/Terrain/Lit");
        foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(terrain, "URP terrain material");
            terrain.materialTemplate = terrainMat;
        }
        Material skyMat = LoadOrCreateMaterial(MaterialFolder + "/URP_Sky.mat", "Skybox/Procedural");
        RenderSettings.skybox = skyMat;
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.fog = false;
        DynamicGI.UpdateEnvironment();

        // ---------- 6. Light brightness for URP (URP does not use real-world units) ----------
        Light sun = atmosphere.sun;
        if (sun != null) { Undo.RecordObject(sun, "Sun"); sun.intensity = atmosphere.surfaceSunIntensity; }
        if (rig != null)
        {
            SetSubmarineLightBrightness(rig);
            // Keep the sea out of the cockpit
            if (rig.GetComponent<OceanCabinMask>() == null) Undo.AddComponent<OceanCabinMask>(rig);

            var controller = rig.GetComponent<SubmarineController>();
            if (controller != null) { Undo.RecordObject(controller, "Headlights"); controller.headlightBrightness = 1f; }
        }

        // Post-processing on the camera
        Camera cam = Camera.main;
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) { Undo.RecordObject(data, "Post processing"); data.renderPostProcessing = true; }
        }

        // ---------- 7. Switch off HDRP-only objects (kept, not deleted) ----------
        foreach (var water in Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.WaterSurface>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            SetActive(water.gameObject, false);
        SetActive(GameObject.Find("Underwater Volume"), false);
        SetActive(GameObject.Find("Volume Profile"), false);
        foreach (var zm in Object.FindObjectsByType<OceanZoneManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(zm, "Disable HDRP zones");
            zm.enabled = false;
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(ocean.gameObject.scene);
        Selection.activeGameObject = ocean.gameObject;
        Debug.Log("[URP Ocean] Set up complete: Ocean_URP, Ocean_Atmosphere_URP, URP_Global_Volume, URP_Underwater_Volume, " +
                  "URP terrain material and sky. HDRP-only objects switched off.");
    }

    // ---------------------------------------------------------------------------------
    /// <summary>
    /// URP light falloff is "1 / distance²", so a headlight needs a big number to light the seabed 20-30 m away.
    /// Headlights 1500 (≈ 1.7 at 30 m), flood lights 250, cockpit glows 1.
    /// </summary>
    [MenuItem("Tools/Deep Ocean/URP/Brighter Submarine Lights")]
    static void BrighterLightsMenu()
    {
        GameObject rig = GameObject.Find("Submarine_Rig");
        if (rig == null) { EditorUtility.DisplayDialog("Lights", "Submarine_Rig not found in this scene.", "OK"); return; }
        SetSubmarineLightBrightness(rig);
        EditorSceneManager.MarkSceneDirty(rig.scene);
        Debug.Log("[URP Ocean] Submarine lights set: headlights 1500 (range 120 m), flood lights 250 (range 50 m), cockpit 1.");
    }

    static void SetSubmarineLightBrightness(GameObject rig)
    {
        foreach (Light light in rig.GetComponentsInChildren<Light>(true))
        {
            Undo.RecordObject(light, "Submarine light");
            if (light.name.Contains("Headlight")) { light.intensity = 1500f; light.range = 120f; }
            else if (light.name.StartsWith("Aux_")) { light.intensity = 250f; light.range = 50f; }
            else { light.intensity = 1f; light.range = 4f; }
        }
        var controller = rig.GetComponent<SubmarineController>();
        if (controller != null)
        {
            Undo.RecordObject(controller, "Light ranges");
            controller.headlightBrightness = 1f;
            controller.headlightRange = 120f;
            controller.auxLightRange = 50f;
        }
    }

    /// <summary>Adds a Volume that only switches on in VR: brighter, more contrast and colour, softer tonemapping,
    /// and turns on 4x MSAA (smoother edges in the headset).</summary>
    [MenuItem("Tools/Deep Ocean/URP/Add VR Colour Boost")]
    static void AddVRBoost()
    {
        var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urpAsset == null)
        {
            EditorUtility.DisplayDialog("VR Colour Boost", "The project is not using URP.", "OK");
            return;
        }
        EnsureFolder(ProfileFolder);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        Undo.RecordObject(urpAsset, "MSAA");
        urpAsset.msaaSampleCount = 4;
        EditorUtility.SetDirty(urpAsset);

        Volume boost = FindOrCreateVolume("URP_VR_Boost_Volume", 5f, 0f);
        if (boost.sharedProfile == null)
        {
            var profile = CreateProfile(ProfileFolder + "/URP_VR_Boost_Profile.asset");
            var colour = AddToProfile<URP.ColorAdjustments>(profile);
            colour.postExposure.Override(0.35f);
            colour.contrast.Override(12f);
            colour.saturation.Override(22f);
            var tone = AddToProfile<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);   // ACES looks dark and flat on headset screens
            boost.sharedProfile = profile;
            AssetDatabase.SaveAssets();
        }
        if (boost.GetComponent<VRLookBoost>() == null) Undo.AddComponent<VRLookBoost>(boost.gameObject);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(boost.gameObject.scene);
        Selection.activeGameObject = boost.gameObject;
        Debug.Log("[URP Ocean] VR Colour Boost added (only active with a headset). MSAA set to 4x.");
    }

    static Material LoadOrCreateMaterial(string path, string shaderName)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        Shader shader = Shader.Find(shaderName);
        if (shader == null) { Debug.LogError($"[URP Ocean] Shader '{shaderName}' not found."); return null; }
        mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
        EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Volume FindOrCreateVolume(string name, float priority, float weight)
    {
        GameObject go = GameObject.Find(name);
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, name);
        }
        var volume = go.GetComponent<Volume>();
        if (volume == null) volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = priority;
        volume.weight = weight;
        return volume;
    }

    static VolumeProfile CreateProfile(string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        return existing != null ? existing : VolumeProfileFactory.CreateVolumeProfileAtPath(path);
    }

    static T AddToProfile<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T existing)) return existing;
        T component = profile.Add<T>(true);
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);
        return component;
    }

    static Light FindSun()
    {
        Light best = null;
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (l.type != LightType.Directional) continue;
            if (l.name == "Sun") return l;
            if (best == null) best = l;
        }
        return best;
    }

    static OceanScaleSettings FindScaleSettings()
    {
        string[] guids = AssetDatabase.FindAssets("t:OceanScaleSettings");
        return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<OceanScaleSettings>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
    }

    static void SetActive(GameObject go, bool active)
    {
        if (go == null || go.activeSelf == active) return;
        Undo.RecordObject(go, "Switch HDRP object");
        go.SetActive(active);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
