// Puts the Abyssal Garden into an existing project's scene WITHOUT changing that scene:
//   Abyssal Garden > Integration > Make Abyssal Copy of the Open Scene
// It creates two NEW scenes next to the open one and never edits the original:
//   <Scene>_Abyssal.unity       a copy of the open scene, with
//                                - "Ocean_Seabed" switched off (the old terrain would overlap the new world and
//                                  push the submarine up out of its ground),
//                                - the submarine (the root object with NovaController / named Submarine_Rig) moved to
//                                  float above the kelp garden (same height, new x and z),
//                                - an "Abyssal Environment Loader" that loads the environment scene when you press Play.
//   AbyssalEnvironment.unity     only the "Abyssal Garden" object (AbyssalWorld). No camera, no player, no lights.
// Build Settings are not changed.
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AbyssalGarden.EditorTools
{
    public static class AbyssalIntegration
    {
        public const string EnvSceneFile = "AbyssalEnvironment.unity";
        public static readonly Vector2 StartXZ = new Vector2(10, 7); // above the kelp garden, by the stone whale tail

        [MenuItem("Abyssal Garden/Integration/Make Abyssal Copy of the Open Scene")]
        static void Menu()
        {
            var s = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(s.path)) { EditorUtility.DisplayDialog("Abyssal Garden", "Save the open scene first.", "OK"); return; }
            string dst = CopyPath(s.path);
            if (!EditorUtility.DisplayDialog("Abyssal Garden",
                    $"This creates two NEW scenes and does not change '{Path.GetFileName(s.path)}':\n\n" +
                    $"  {Path.GetFileName(dst)}  (a copy: old seabed off, submarine moved over the kelp garden, environment loader added)\n" +
                    $"  {EnvSceneFile}  (only the Abyssal Garden environment)\n\nBuild Settings are not changed.", "Create", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string result = MakeCopy(s.path, out string report);
            if (result != null) EditorUtility.DisplayDialog("Abyssal Garden", report, "OK");
        }

        static string CopyPath(string src) => Path.GetDirectoryName(src).Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(src) + "_Abyssal.unity";

        /// <summary>Returns the path of the new scene, or null. The original scene file is never written.</summary>
        public static string MakeCopy(string srcPath, out string report)
        {
            var log = new StringBuilder();
            string dir = Path.GetDirectoryName(srcPath).Replace('\\', '/');
            string dst = CopyPath(srcPath), env = dir + "/" + EnvSceneFile;
            if (File.Exists(dst)) { report = $"'{dst}' already exists. Delete or rename it first; nothing was changed."; Debug.LogWarning("[Abyssal Garden] " + report); return null; }
            if (!AssetDatabase.CopyAsset(srcPath, dst)) { report = "Could not copy " + srcPath; Debug.LogError("[Abyssal Garden] " + report); return null; }
            log.AppendLine("Created " + dst);
            var scene = EditorSceneManager.OpenScene(dst, OpenSceneMode.Single);
            if (!File.Exists(env)) { CreateEnvironmentScene(env); log.AppendLine("Created " + env); }
            else log.AppendLine("Kept the existing " + env);
            bool seabed = false, sub = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Ocean_Seabed") { root.SetActive(false); seabed = true; log.AppendLine("Switched off 'Ocean_Seabed' (in the copy)"); }
                if (!sub && (root.GetComponent("NovaController") != null || root.name == "Submarine_Rig"))
                {
                    Vector3 p = root.transform.position;
                    root.transform.position = new Vector3(StartXZ.x, p.y, StartXZ.y);
                    sub = true; log.AppendLine($"Moved '{root.name}' from {p} to {root.transform.position} (in the copy)");
                }
            }
            if (!seabed) log.AppendLine("No root object named 'Ocean_Seabed' was found: switch the old seabed off by hand.");
            if (!sub) log.AppendLine("No submarine (NovaController / Submarine_Rig) was found at the root: move it by hand.");
            var loader = new GameObject("Abyssal Environment Loader");
            loader.AddComponent<AbyssalEnvironmentLoader>().environmentScenePath = env;
            log.AppendLine("Added 'Abyssal Environment Loader'");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report = log.ToString();
            Debug.Log("[Abyssal Garden] Integration:\n" + report);
            return dst;
        }

        /// <summary>A scene that holds only the AbyssalWorld object, set up to share the screen with a host project.</summary>
        public static void CreateEnvironmentScene(string path)
        {
            var active = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var go = new GameObject("Abyssal Garden");
            SceneManager.MoveGameObjectToScene(go, scene);
            var w = go.AddComponent<AbyssalWorld>();
            w.solidShader = Shader.Find("Abyssal/Solid"); w.leafShader = Shader.Find("Abyssal/Leaf"); w.creatureShader = Shader.Find("Abyssal/Creature");
            w.spriteShader = Shader.Find("Abyssal/Sprite"); w.surfaceShader = Shader.Find("Abyssal/Surface"); w.backdropShader = Shader.Find("Abyssal/Backdrop");
            w.raysShader = Shader.Find("Abyssal/Rays"); w.bakeShader = Shader.Find("Hidden/Abyssal/Bake");
            w.densityCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>(AbyssalSetup.Root + "/Resources/AbyssalShaders/AbyssalDensity.compute");
            w.drawWaterSurface = false;                           // the host draws the sea surface (URPOcean)
            w.backdrop = AbyssalWorld.BackdropMode.UnderwaterOnly; // keep the host's sky above water
            w.diver = null; w.hud = null; w.previewLamp = false;
            go.AddComponent<SubmarineLightBridge>();              // the submarine's headlights and flood lights
            EditorSceneManager.SaveScene(scene, path);
            EditorSceneManager.CloseScene(scene, true);
            if (active.IsValid()) SceneManager.SetActiveScene(active);
        }
    }

    /// <summary>Command-line test of the integration, for a DISPOSABLE copy of a project only:
    /// Unity.exe -batchmode -projectPath P -executeMethod AbyssalGarden.EditorTools.AbyssalIntegrationTest.Run -agScene S -agOut DIR</summary>
    public static class AbyssalIntegrationTest
    {
        public static void Run()
        {
            string src = null, outDir = Path.GetFullPath("IntegrationTest");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) { if (args[i] == "-agScene") src = args[i + 1]; if (args[i] == "-agOut") outDir = args[i + 1]; }
            Directory.CreateDirectory(outDir);
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                string srcHash = Hash(src);
                string dst = AbyssalIntegration.MakeCopy(src, out string report);
                if (dst == null) throw new Exception(report);
                Debug.Log("[IntegrationTest] original scene unchanged: " + (Hash(src) == srcHash));
                var scene = EditorSceneManager.OpenScene(dst, OpenSceneMode.Single);
                string env = Path.GetDirectoryName(src).Replace('\\', '/') + "/" + AbyssalIntegration.EnvSceneFile;
                EditorSceneManager.OpenScene(env, OpenSceneMode.Additive);
                var world = UnityEngine.Object.FindFirstObjectByType<AbyssalWorld>();
                world.BuildNow();
                Debug.Log("[IntegrationTest] " + world.Stats);
                GameObject rig = null;
                foreach (var r in scene.GetRootGameObjects()) if (r.GetComponent("NovaController") != null || r.name == "Submarine_Rig") rig = r;
                var cam = rig.GetComponentInChildren<Camera>(true);
                Debug.Log($"[IntegrationTest] camera '{cam.name}', rig at {rig.transform.position}");
                // (rig position, look-at) pairs: the start at the surface, the kelp garden, the Blue Hole rim, twilight, the vents
                var shots = new (string name, Vector3 pos, Vector3 look, bool lamp)[]
                {
                    ("1_start_surface", rig.transform.position, rig.transform.position + new Vector3(-10, -6, -30), false),
                    ("2_kelp_garden", new Vector3(12, -33, 9), new Vector3(-9, -31, -10), false),
                    ("3_blue_hole_rim", world.ViewPos[6], world.ViewLook[6], false),
                    ("4_twilight", world.ViewPos[7], world.ViewLook[7], false),
                    ("5_vents", world.ViewPos[9], world.ViewLook[9], true),
                };
                int w = 1600, h = 900; var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                foreach (var s in shots)
                {
                    rig.transform.SetPositionAndRotation(s.pos, Quaternion.LookRotation(s.look - s.pos));
                    world.previewLamp = s.lamp;
                    var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var old = cam.targetTexture; cam.targetTexture = rt;
                    for (int k = 0; k < 3; k++) cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
                    cam.targetTexture = old; RenderTexture.ReleaseTemporary(rt);
                    File.WriteAllBytes(Path.Combine(outDir, s.name + ".png"), tex.EncodeToPNG());
                    Debug.Log("[IntegrationTest] wrote " + s.name);
                }
                world.Clear();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[IntegrationTest] failed: " + e); EditorApplication.Exit(1); }
        }

        static string Hash(string p) { using (var md5 = System.Security.Cryptography.MD5.Create()) return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(p))); }

        /// <summary>Lights and cabin test on an existing integrated copy (DISPOSABLE project only): switches the
        /// submarine's lights on the way SubmarineController does at Play, sets the cabin dry zone the way
        /// OceanCabinMask does, and renders from the cockpit camera. -agScene is the *_Abyssal scene.</summary>
        public static void RunLights()
        {
            string dst = null, outDir = Path.GetFullPath("IntegrationTest");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) { if (args[i] == "-agScene") dst = args[i + 1]; if (args[i] == "-agOut") outDir = args[i + 1]; }
            Directory.CreateDirectory(outDir);
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var scene = EditorSceneManager.OpenScene(dst, OpenSceneMode.Single);
                EditorSceneManager.OpenScene(Path.GetDirectoryName(dst).Replace('\\', '/') + "/" + AbyssalIntegration.EnvSceneFile, OpenSceneMode.Additive);
                var world = UnityEngine.Object.FindFirstObjectByType<AbyssalWorld>();
                if (world.GetComponent<SubmarineLightBridge>() == null) world.gameObject.AddComponent<SubmarineLightBridge>();
                world.BuildNow();
                GameObject rig = null;
                foreach (var r in scene.GetRootGameObjects()) if (r.GetComponent("NovaController") != null || r.name == "Submarine_Rig") rig = r;
                var cam = rig.GetComponentInChildren<Camera>(true);
                // lights as SubmarineController sets them in URP (brightest = 1500, ratios kept, LED 5600 K)
                var lights = rig.GetComponentsInChildren<Light>(true); float maxSpot = 0;
                foreach (var l in lights) if (l.type == LightType.Spot) maxSpot = Mathf.Max(maxSpot, l.intensity);
                int nh = 0, na = 0;
                foreach (var l in lights)
                {
                    if (l.type != LightType.Spot) continue;
                    bool head = l.name.Contains("Headlight"), aux = l.name.StartsWith("Aux_");
                    if (!head && !aux) continue;
                    l.intensity = l.intensity * 1500f / Mathf.Max(maxSpot, 1e-3f); l.range = head ? 120 : 50; l.useColorTemperature = true; l.colorTemperature = 5600; l.color = Color.white; l.enabled = true;
                    if (head) nh++; else na++;
                }
                Debug.Log($"[LightsTest] {nh} headlights and {na} flood lights switched on");
                // cabin dry zone as OceanCabinMask computes it (from the rig's Box Collider)
                var box = rig.GetComponent<BoxCollider>();
                void Cabin(bool on)
                {
                    Shader.SetGlobalFloat("_OceanCabinEnabled", on && box != null ? 1 : 0);
                    if (box == null) return;
                    Vector3 half = Vector3.Scale(box.size * 0.5f * 0.95f, rig.transform.lossyScale);
                    Shader.SetGlobalMatrix("_OceanCabinWorldToLocal", Matrix4x4.TRS(rig.transform.TransformPoint(box.center), rig.transform.rotation, Vector3.one).inverse);
                    Shader.SetGlobalVector("_OceanCabinHalfSize", half);
                }
                var shots = new (string name, Vector3 pos, Vector3 look, bool cabin)[]
                {
                    ("L1_midnight_wall_headlights", world.ViewPos[8] + new Vector3(-8, 0, 2), world.ViewLook[8], true),
                    ("L2_vents_headlights", world.ViewPos[9], world.ViewLook[9], true),
                    // parked ON a kelp column (one of the hand-placed columns beside viewpoint 3), so its stems pass through the hull
                    ("L3_in_kelp_cabin_mask_ON", new Vector3(-21.4f, -30, -107.2f), new Vector3(-5, -30, -112), true),
                    ("L4_in_kelp_cabin_mask_OFF", new Vector3(-21.4f, -30, -107.2f), new Vector3(-5, -30, -112), false),
                };
                world.timeOverride = 100; // identical animation in every shot, so ON / OFF differ only by the mask
                int w = 1600, h = 900; var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                foreach (var s in shots)
                {
                    rig.transform.SetPositionAndRotation(s.pos, Quaternion.LookRotation(s.look - s.pos));
                    Cabin(s.cabin);
                    var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var old = cam.targetTexture; cam.targetTexture = rt;
                    for (int k = 0; k < 3; k++) cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
                    cam.targetTexture = old; RenderTexture.ReleaseTemporary(rt);
                    File.WriteAllBytes(Path.Combine(outDir, s.name + ".png"), tex.EncodeToPNG());
                    Debug.Log("[LightsTest] wrote " + s.name);
                }
                world.Clear();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[LightsTest] failed: " + e); EditorApplication.Exit(1); }
        }
    }
}
