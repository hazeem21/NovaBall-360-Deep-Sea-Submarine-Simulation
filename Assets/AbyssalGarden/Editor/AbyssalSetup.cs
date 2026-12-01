// Editor tooling: sets the project up the first time it is opened (URP asset, linear colour, the scene), plus the
// "Abyssal Garden" menu and a batch-mode capture used for testing.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if ABYSS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace AbyssalGarden.EditorTools
{
    [InitializeOnLoad]
    public static class AbyssalSetup
    {
        public const string Root = "Assets/AbyssalGarden";
        public const string ScenePath = Root + "/Scenes/AbyssalGarden.unity";

        // First-open setup, for the standalone Abyssal Garden project ONLY: it runs when the project has no render
        // pipeline and no scenes in Build Settings yet. When this folder is copied into an existing project
        // (which already has a pipeline and its own scenes) it does nothing at all.
        static AbyssalSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool("AbyssalGardenSetupDone", false)) return;
                SessionState.SetBool("AbyssalGardenSetupDone", true);
                if (File.Exists(ScenePath)) return;
                if (GraphicsSettings.defaultRenderPipeline != null || EditorBuildSettings.scenes.Length > 0) return; // an existing project: leave it alone
                ConfigurePipeline();
                CreateScene();
                Debug.Log("[Abyssal Garden] Created " + ScenePath + ". Press Play to dive in.");
            };
        }

        /// <summary>Creates and assigns a URP asset, but only when the project has no render pipeline yet.
        /// An existing pipeline asset is never modified.</summary>
        [MenuItem("Abyssal Garden/Configure Render Pipeline (URP)")]
        public static void ConfigurePipeline()
        {
#if ABYSS_URP
            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                string dir = Root + "/Settings";
                if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Root, "Settings");
                var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(rd, dir + "/AbyssalURP_Renderer.asset");
                var asset = UniversalRenderPipelineAsset.Create(rd);
                asset.supportsCameraDepthTexture = true;
                asset.supportsHDR = true;
                asset.msaaSampleCount = 4;
                asset.renderScale = 1;
                AssetDatabase.CreateAsset(asset, dir + "/AbyssalURP.asset");
                GraphicsSettings.defaultRenderPipeline = asset;
                int q = QualitySettings.GetQualityLevel();
                for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = asset; }
                QualitySettings.SetQualityLevel(q, false);
                AssetDatabase.SaveAssets();
                Debug.Log("[Abyssal Garden] Created and assigned a URP asset at " + dir);
            }
            else if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset u && !u.supportsCameraDepthTexture)
            {
                Debug.LogWarning("[Abyssal Garden] The render pipeline asset '" + u.name + "' has Depth Texture off. The light shafts need it; " +
                                 "turn it on yourself if you want them (this tool does not change existing pipeline assets).");
            }
#endif
        }

        /// <summary>Makes the standalone demo scene (with its own swimmer camera). Asks to save open scenes first and
        /// adds the scene to Build Settings without removing the ones already there.</summary>
        [MenuItem("Abyssal Garden/Create Demo Scene (own camera)")]
        public static void CreateScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!AssetDatabase.IsValidFolder(Root + "/Scenes")) AssetDatabase.CreateFolder(Root, "Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Populate();
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black;
            RenderSettings.fog = false;
            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath)) { list.Add(new EditorBuildSettingsScene(ScenePath, list.Count == 0)); EditorBuildSettings.scenes = list.ToArray(); }
        }

        /// <summary>Adds the world, the diver rig with its camera, HUD, sound and post-processing to the open scene.</summary>
        public static AbyssalWorld Populate()
        {
            var wgo = new GameObject("Abyssal Garden");
            var world = wgo.AddComponent<AbyssalWorld>();
            world.solidShader = Shader.Find("Abyssal/Solid"); world.leafShader = Shader.Find("Abyssal/Leaf"); world.creatureShader = Shader.Find("Abyssal/Creature");
            world.spriteShader = Shader.Find("Abyssal/Sprite"); world.surfaceShader = Shader.Find("Abyssal/Surface"); world.backdropShader = Shader.Find("Abyssal/Backdrop");
            world.raysShader = Shader.Find("Abyssal/Rays"); world.bakeShader = Shader.Find("Hidden/Abyssal/Bake");

            var rig = new GameObject("Diver");
            rig.transform.position = new Vector3(10, -40, 7);
            rig.AddComponent<CharacterController>();
            var diver = rig.AddComponent<DiverController>();
            var cgo = new GameObject("Diver Camera") { tag = "MainCamera" };
            cgo.transform.SetParent(rig.transform, false);
            var cam = cgo.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 1200; cam.fieldOfView = 62;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.allowHDR = true;
            cgo.AddComponent<AudioListener>();
            var snd = cgo.AddComponent<OceanSoundscape>(); snd.world = world;
            var post = cgo.AddComponent<UnderwaterPost>(); post.postShader = Shader.Find("Hidden/Abyssal/Post");
            diver.cam = cam;

            var hud = wgo.AddComponent<DiveHUD>();
            hud.world = world; hud.diver = diver;
            world.diver = diver; world.hud = hud;
            return world;
        }

        [MenuItem("Abyssal Garden/Preview World In Editor")]
        public static void Preview()
        {
            var w = UnityEngine.Object.FindFirstObjectByType<AbyssalWorld>();
            if (w == null) { EditorUtility.DisplayDialog("Abyssal Garden", "There is no AbyssalWorld in the open scene. Use Abyssal Garden > Create Scene first.", "OK"); return; }
            try { EditorUtility.DisplayProgressBar("Abyssal Garden", "Building the world…", 0.5f); w.BuildNow(); }
            finally { EditorUtility.ClearProgressBar(); }
            SceneView.RepaintAll();
        }

        [MenuItem("Abyssal Garden/Clear Editor Preview")]
        public static void ClearPreview()
        {
            var w = UnityEngine.Object.FindFirstObjectByType<AbyssalWorld>();
            if (w != null) w.Clear();
            SceneView.RepaintAll();
        }
    }

    /// <summary>Batch-mode test: builds a Windows player of the scene.
    /// Unity.exe -batchmode -projectPath P -executeMethod AbyssalGarden.EditorTools.AbyssalPlayerBuild.Run -agOut DIR</summary>
    public static class AbyssalPlayerBuild
    {
        public static void Run()
        {
            string outDir = Path.GetFullPath("Build");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-agOut") outDir = args[i + 1];
            try
            {
                AbyssalSetup.ConfigurePipeline();
                if (!File.Exists(AbyssalSetup.ScenePath)) AbyssalSetup.CreateScene();
                var report = UnityEditor.BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { AbyssalSetup.ScenePath },
                    locationPathName = Path.Combine(outDir, "AbyssalGarden.exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                });
                Debug.Log($"[Build] {report.summary.result}, {report.summary.totalSize / 1048576} MB, {report.summary.totalErrors} errors, {report.summary.totalTime.TotalSeconds:0} s");
                EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e) { Debug.LogError("[Build] failed: " + e); EditorApplication.Exit(1); }
        }
    }

    /// <summary>Batch-mode test: builds the world and renders the viewpoints to PNG files.
    /// Unity.exe -batchmode -projectPath P -executeMethod AbyssalGarden.EditorTools.AbyssalCapture.Run -agOut DIR</summary>
    public static class AbyssalCapture
    {
        public static void Run()
        {
            string outDir = Path.GetFullPath("Captures");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-agOut") outDir = args[i + 1];
            int w = 1600, h = 900;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-agSize") { var p = args[i + 1].Split('x'); w = int.Parse(p[0]); h = int.Parse(p[1]); }
            string only = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-agViews") only = args[i + 1];
            Directory.CreateDirectory(outDir);
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                AbyssalSetup.ConfigurePipeline();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                RenderSettings.skybox = null;
                var world = AbyssalSetup.Populate();
                var t0 = Time.realtimeSinceStartup;
                world.BuildNow();
                Debug.Log($"[Capture] build took {Time.realtimeSinceStartup - t0:0.0} s. {world.Stats}");
                var cam = world.diver.cam;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 };
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var post = cam.GetComponent<UnderwaterPost>(); post.enabled = false; post.enabled = true;
                for (int v = 0; v < world.ViewPos.Count; v++)
                {
                    if (only != null && Array.IndexOf(only.Split(','), v.ToString()) < 0) continue;
                    var pos = world.ViewPos[v]; var look = world.ViewLook[v];
                    world.diver.transform.position = pos;
                    cam.transform.localPosition = Vector3.zero;
                    cam.transform.rotation = Quaternion.LookRotation(look - pos);
                    world.diver.lampOn = pos.y < -150;
                    var ldr = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    cam.targetTexture = ldr;
                    for (int k = 0; k < 3; k++) cam.Render(); // let the volume and water settle
                    RenderTexture.active = ldr;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                    RenderTexture.active = null; cam.targetTexture = null;
                    RenderTexture.ReleaseTemporary(ldr);
                    string name = $"{v:00}_{world.ViewName[v].Replace(' ', '_')}.png";
                    File.WriteAllBytes(Path.Combine(outDir, name), tex.EncodeToPNG());
                    Debug.Log($"[Capture] wrote {name} at {pos}");
                }
                UnityEngine.Object.DestroyImmediate(rt);
                world.Clear();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[Capture] failed: " + e);
                EditorApplication.Exit(1);
            }
        }
    }
}
