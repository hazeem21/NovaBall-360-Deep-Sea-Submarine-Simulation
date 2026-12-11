// Builds the whole world procedurally (on worker threads where it can) and draws it for every camera.
// Put it on one GameObject in the scene (the "Abyssal Garden > Create Scene" menu does this for you).
//
// OPTIMIZED VERSION. Changes are marked with "OPT:" comments:
//   - the build leaves some CPU cores free, so the game stays smooth while the world is built
//   - mesh colliders are cooked on worker threads (Physics.BakeMesh) instead of on the main thread
//   - from above the sea (helicopter, crane) the creatures / bubbles / jellies are not drawn and plants/props
//     are drawn at a shorter distance
//   - the sea-surface grid resolution is adjustable
//   - no per-frame garbage in Update()
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalGarden
{
    [ExecuteAlways]
    public class AbyssalWorld : MonoBehaviour
    {
        [Header("Size")]
        [Tooltip("The world size is set in this asset (World Scale), so every script can read it before this scene has loaded. " +
                 "Click it to change the size.")]
        public AbyssalWorldSettings sizeSettings;
        [Tooltip("Read-only: the World Scale in use."), SerializeField] float worldScaleInUse = 1;

        public enum Detail { High = 0, Medium = 1, Low = 2 }

        [Header("Quality")]
        [Tooltip("High keeps every leaf; Medium half; Low a quarter, with coarser rocks.")]
        public Detail detail = Detail.High;
        [Range(0.5f, 1.5f), Tooltip("Scales the draw distance of plants and props.")] public float drawDistance = 1;
        [Range(6, 48)] public int lightShaftSteps = 28;

        // OPT: performance settings
        [Header("Performance")]
        [Tooltip("Camera ABOVE the sea (helicopter, crane): don't draw the creatures, bubbles, glints and jellies. " +
                 "You can't see them from up there, and they cost draw calls.")]
        public bool hideCreaturesAboveWater = true;
        [Range(0.2f, 1f), Tooltip("Camera ABOVE the sea: scales the draw distance of rocks, kelp and props. 1 = same as underwater.")]
        public float aboveWaterDrawScale = 0.5f;
        [Tooltip("CPU cores kept free for the game while the world is built. Higher = smoother start, a slightly longer build. " +
                 "(The Editor preview build always uses all cores.)")]
        [Range(0, 8)] public int coresLeftFree = 3;
        [Tooltip("Cook the terrain mesh colliders on worker threads (Physics.BakeMesh) instead of on the main thread. " +
                 "Removes most of the stutter while the cliffs are raised.")]
        public bool bakeCollidersOnWorkers = true;
        [Range(60, 220), Tooltip("Sea surface wave mesh: cells x cells quads around the camera. 220 = original look; 160 = about half the vertices.")]
        public int surfaceCells = 160;
        [Tooltip("Don't draw the world for cameras that render into a texture (instrument screens). Leave OFF unless you know " +
                 "none of your screens show the sea. Those cameras would otherwise draw the whole world again.")]
        public bool skipRenderTextureCameras = false;

        [Header("Scene")]
        public bool buildOnPlay = true;
        [Tooltip("Also build the world in Edit mode, so it shows in the Scene and Game views without pressing Play. It rebuilds by itself after script reloads, opening the scene and leaving Play mode.")]
        public bool previewInEditor = false;   // OPT: off by default (a rebuild on every script reload is slow and can crash the Editor)
        public DiverController diver;
        public DiveHUD hud;
        [Tooltip("Viewpoint the diver starts at (0-5 garden, 6 rim, 7 twilight, 8 midnight, 9 abyss, 10 hadal).")] public int startView = 0;
        [Tooltip("Turns the headlamp on for cameras without a diver (editor preview, captures).")] public bool previewLamp;

        public enum BackdropMode { Always, UnderwaterOnly, Off }
        [Header("Integration (when used inside another project)")]
        [Tooltip("Off when the host project draws its own sea surface (for example URPOcean).")] public bool drawWaterSurface = true;
        [Tooltip("The distant-water fill behind everything. UnderwaterOnly keeps the host project's sky when the camera is above the sea.")]
        public BackdropMode backdrop = BackdropMode.Always;
        [Tooltip("Sun shafts and the headlamp beam (a full-screen pass that needs the camera depth texture).")] public bool drawLightShafts = true;
        [Tooltip("Draw nothing above the sea surface. The outer rock wall and a few pillars rise a little out of the water; " +
                 "the underwater lighting can't draw them in the open air, so they would show as a flat blue band on the horizon. " +
                 "Their colliders stay, so the edge of the world still stops the submarine.")]
        public bool hideAboveWater = true;

        [Header("Sea Surface (when Draw Water Surface is on)")]
        [Tooltip("Water colour where the sea is shallow (cetek): over sand banks, reef tops, near the shore.")]
        public Color shallowWaterColour = new Color(0.45f, 0.95f, 0.86f);
        [Tooltip("Water colour over medium depths.")]
        public Color midWaterColour = new Color(0.05f, 0.70f, 0.88f);
        [Tooltip("Water colour over deep water.")]
        public Color deepWaterColour = new Color(0.01f, 0.16f, 0.40f);
        [Tooltip("Real water depth (m) where the colour has become the medium (aqua) colour.")]
        public float midWaterDepth = 12f;
        [Tooltip("Real water depth (m) where it is fully the deep colour.")]
        public float deepWaterDepth = 70f;
        [Tooltip("How clear the water is: metres of water you can see the seabed through from above. Higher = more see-through.")]
        [Range(1f, 150f)] public float waterClarity = 35f;
        [Tooltip("Brightness of the water colour seen from above.")]
        [Range(0.2f, 3f)] public float waterColourStrength = 1f;
        [Tooltip("Height of the swell, crest to trough (m). 0 = flat calm.")]
        [Range(0f, 4f)] public float waveHeight = 0.8f;
        [Tooltip("Length of the longest waves (m).")]
        [Range(5f, 200f)] public float waveLength = 45f;
        [Range(0f, 3f)] public float waveSpeed = 1f;
        [Tooltip("White foam on very shallow water and on the wave crests.")]
        [Range(0f, 1f)] public float surfaceFoam = 0.7f;
        [Tooltip("How much the sea mirrors the sky. 0 = normal water, 1 = full mirror.")]
        [Range(0f, 1f)] public float skyReflection = 0.7f;

        [Header("Sunlight")]
        [Tooltip("Real ocean depth (m, as on the depth gauge) where the sunlight starts to fade.")]
        public float sunFadesFrom = 150f;
        [Tooltip("Real ocean depth (m) where no sunlight is left: only your lamps and glowing animals.")]
        public float sunGoneAt = 800f;

        [Header("Physics")]
        [Tooltip("Gives the fish schools, mantas, jellyfish and other creatures invisible Rigidbodies, so the submarine cannot pass through them.")]
        public bool creatureColliders = true;
        [Tooltip("Makes the rocks, boulders, coral, sponges, chimneys, basalt, crystals and the wrecks solid near the submarine (a pool of invisible colliders), " +
                 "so the submarine and the OceanViz fish bump into them. The seabed and cliffs are always solid.")]
        public bool propColliders = true;
        [Tooltip("The Abyssal Garden's own simple anglerfish (dark shapes with a glowing lure). Off: replaced by the OceanViz 'Angler Fish' " +
                 "(Tools > OceanViz Fish > Add All Fish To Open Scene).")]
        public bool abyssalAnglers = false;
        /// <summary>The clock the creature shader animates with; the creature bodies follow the same clock.</summary>
        public float CreatureTime => Now;

        [Header("Shaders (found automatically if empty)")]
        public Shader solidShader, leafShader, creatureShader, spriteShader, surfaceShader, backdropShader, raysShader, bakeShader;
        public ComputeShader densityCompute;
        [Tooltip("Sample the terrain on the GPU (fast). Off: on worker threads (slow in the Editor).")] public bool useGpuDensity = true;

        // ---- state
        [NonSerialized] public bool Ready;
        [NonSerialized] public float Progress;
        [NonSerialized] public string Status = "";
        [NonSerialized] public string Stats = "";
        [NonSerialized] public List<Vector4> VentLights = new List<Vector4>();
        [NonSerialized] public List<Vector3> ViewPos = new List<Vector3>(), ViewLook = new List<Vector3>();
        [NonSerialized] public List<string> ViewName = new List<string>();
        public bool Building { get; private set; }

        GameObject terrainRoot;
        readonly List<GpuLayer> layers = new List<GpuLayer>();
        readonly List<GpuBatch> batches = new List<GpuBatch>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        Material surfaceMat, backdropMat, raysMat, bakeMat;
        RenderTexture detailRT, waterRT;
        Texture2D groundMap, seabedMap; Texture3D volume;
        int SurfaceCells => Mathf.Clamp(surfaceCells, 60, 220);   // OPT: adjustable (was a constant 220)
        readonly Plane[] planes = new Plane[6];
        SubmarineLightBridge lightBridge; bool bridgeLooked;
        int lastWaterFrame = -1;
        Vector3 viewOrigin;            // the Origin the ViewPos / ViewLook lists were made for
        bool warnedRotation;
        float Det => (detail == Detail.High ? 1f : detail == Detail.Medium ? 0.85f : 0.7f) * drawDistance;

        // OPT: batches before this index are set pieces (visible from above); from here on: creatures + sprites (underwater only)
        int firstCreatureBatch;
        // OPT: limits the worker threads of the build, so the main thread and the render thread keep getting CPU time
        static ParallelOptions Po = new ParallelOptions();
        // OPT: was allocated every frame in Update()
        static readonly KeyCode[] ViewKeys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0, KeyCode.Minus };

        // ---------------------------------------------------------------- lifecycle
        void OnValidate()
        {
            if (sizeSettings == null) sizeSettings = Resources.Load<AbyssalWorldSettings>("AbyssalWorldSettings");
            worldScaleInUse = Layout.Scale;
#if UNITY_EDITOR
            // Ticking/unticking "Preview In Editor" builds or clears the world right away (after OnValidate returns).
            if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += EditorPreviewSync;
#endif
        }

        /// <summary>The Abyssal World in the scene (null when none is loaded).</summary>
        public static AbyssalWorld Active { get; private set; }

        void OnEnable()
        {
            Active = this;
            SyncOrigin();
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            Camera.onPreCull += OnPreCullCamera;
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += EditorPreviewSync;
#endif
        }

#if UNITY_EDITOR
        /// <summary>Edit mode: builds the world when previewInEditor is on and it isn't built, clears it when turned off.</summary>
        void EditorPreviewSync()
        {
            if (this == null || !isActiveAndEnabled || Application.isPlaying || Application.isBatchMode) return;
            if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || Building) return;
            if (!previewInEditor) { if (Ready) { Clear(); UnityEditor.SceneView.RepaintAll(); } return; }
            if (Ready) return;
            try { UnityEditor.EditorUtility.DisplayProgressBar("Abyssal Garden", "Building the world for the editor preview…", 0.5f); BuildNow(); }
            finally { UnityEditor.EditorUtility.ClearProgressBar(); }
            UnityEditor.SceneView.RepaintAll();
        }
#endif

        void OnDisable()
        {
            if (Active == this) Active = null;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Camera.onPreCull -= OnPreCullCamera;
            Clear();
        }

        void Start()
        {
            if (Application.isPlaying && buildOnPlay && !Ready && !Building) StartCoroutine(Run(Build(false)));
            // test mode: AbyssalGarden.exe -agTour <folder> screenshots every viewpoint, then quits
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; Application.isPlaying && i < args.Length - 1; i++) if (args[i] == "-agTour") StartCoroutine(Tour(args[i + 1]));
        }

        IEnumerator Tour(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            while (!Ready) yield return null;
            yield return new WaitForSeconds(2);
            for (int i = 0; i < ViewPos.Count; i++)
            {
                GoToView(i);
                if (diver != null) diver.lampOn = Layout.DesignY(ViewPos[i].y) < -150;
                yield return new WaitForSeconds(1.5f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"tour_{i:00}.png"));
                yield return new WaitForSeconds(0.5f);
            }
            Debug.Log("[Tour] done, " + Stats);
            Application.Quit();
        }

        IEnumerator Run(IEnumerable steps) { foreach (var s in steps) yield return s; }

        /// <summary>Builds synchronously (used by the editor preview and captures).</summary>
        public void BuildNow()
        {
            if (Building) return;
            Clear();
            foreach (var _ in Build(true)) { }
        }
        public void Clear()
        {
            var creatureBodies = GetComponent<AbyssalCreatureColliders>();
            if (creatureBodies != null) creatureBodies.ClearAll();
            var propBodies = GetComponent<AbyssalPropColliders>();
            if (propBodies != null) propBodies.ClearAll();

            Ready = false;
            foreach (var l in layers) l.Dispose(); layers.Clear();
            foreach (var b in batches) b.Dispose(); batches.Clear();
            firstCreatureBatch = 0;
            foreach (var o in owned) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            owned.Clear();
            if (terrainRoot != null) { if (Application.isPlaying) Destroy(terrainRoot); else DestroyImmediate(terrainRoot); }
            terrainRoot = null; detailRT = waterRT = null; groundMap = null; seabedMap = null; volume = null;
            VentLights.Clear(); ViewPos.Clear(); ViewLook.Clear(); ViewName.Clear();
        }

        T Own<T>(T o) where T : UnityEngine.Object { if (!Application.isPlaying) o.hideFlags = HideFlags.DontSave; owned.Add(o); return o; }
        Shader Find(Shader s, string name) { if (s == null) s = Shader.Find(name); if (s == null) throw new Exception("Shader not found: " + name); return s; }

        IEnumerable Wait(Action work, bool sync)
        {
            var t = Task.Run(work);
            while (!t.IsCompleted) { if (sync) Thread.Sleep(2); else yield return null; }
            if (t.Exception != null) throw t.Exception.InnerException ?? t.Exception;
        }

        // ---------------------------------------------------------------- the build
        IEnumerable Build(bool sync)
        {
            Building = true; Ready = false;
            var t0 = Time.realtimeSinceStartup;
            var sw = System.Diagnostics.Stopwatch.StartNew(); string tm = "";
            void Mark(string what) { tm += $"{what} {sw.Elapsed.TotalSeconds:0.0}s, "; sw.Restart(); }
            int lv = (int)detail;
            // OPT: leave some cores free while building in play mode (the editor preview / captures use them all)
            Po = new ParallelOptions { MaxDegreeOfParallelism = sync ? -1 : Mathf.Max(1, SystemInfo.processorCount - coresLeftFree) };
            Layout.RefreshScale();
            float S = Layout.Scale; worldScaleInUse = S;
            Shader.SetGlobalFloat("_AG_Scale", S);
            SyncOrigin();
            solidShader = Find(solidShader, "Abyssal/Solid"); leafShader = Find(leafShader, "Abyssal/Leaf"); creatureShader = Find(creatureShader, "Abyssal/Creature");
            spriteShader = Find(spriteShader, "Abyssal/Sprite"); surfaceShader = Find(surfaceShader, "Abyssal/Surface"); backdropShader = Find(backdropShader, "Abyssal/Backdrop");
            raysShader = Find(raysShader, "Abyssal/Rays"); bakeShader = Find(bakeShader, "Hidden/Abyssal/Bake");
            if (diver != null) diver.Frozen = true;

            // textures baked on the GPU
            bakeMat = Own(new Material(bakeShader));
            detailRT = Own(new RenderTexture(1024, 1024, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "AG Detail" });
            detailRT.Create();
            Graphics.Blit(null, detailRT, bakeMat, 0);
            waterRT = Own(new RenderTexture(512, 512, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "AG Water" });
            waterRT.Create();
            UpdateWater(0);
            Shader.SetGlobalTexture("_AG_Detail", detailRT);
            Shader.SetGlobalTexture("_AG_Water", waterRT);

            // The sea surface can be drawn from the first frame (seen from above, e.g. from the helicopter), long before
            // the seabed is built. Until the seabed depth map exists, every point counts as open ocean (deep blue).
            surfaceMat = Own(new Material(surfaceShader));
            Shader.SetGlobalVector("_AG_MapST", new Vector4(1e9f, 1e9f, 1f, 1f));

            // 1. density
            Status = "Sculpting the seabed…"; Progress = 0.02f;
            var F = new DensityField();
            if (densityCompute == null) densityCompute = Resources.Load<ComputeShader>("AbyssalShaders/AbyssalDensity");
            if (useGpuDensity && densityCompute != null && SystemInfo.supportsComputeShaders)
            {
                foreach (var s in F.EvaluateGPU(densityCompute, p => Progress = 0.02f + 0.36f * p)) if (!sync) yield return s;
            }
            else foreach (var s in Wait(() => F.Evaluate(p => Progress = 0.02f + 0.36f * p), sync)) yield return s;

            // 2. surface nets + per-vertex light
            Mark("density"); Status = "Carving the Blue Hole…"; Progress = 0.4f;
            var ids = new List<int>();
            for (int i = 0; i < F.data.Length; i++) if (F.data[i] != null) ids.Add(i);
            var chunks = new ChunkMeshData[ids.Count];
            foreach (var s in Wait(() =>
            {
                int done = 0;
                Parallel.For(0, ids.Count, Po, i => { chunks[i] = F.Mesh(ids[i]); if (chunks[i] != null) F.Shade(chunks[i]); Progress = 0.4f + 0.15f * Interlocked.Increment(ref done) / ids.Count; });
            }, sync)) yield return s;

            // 3. terrain objects with colliders
            Mark("meshing"); Status = "Raising the cliffs…";
            terrainRoot = new GameObject("Abyssal Terrain");
            if (!Application.isPlaying) terrainRoot.hideFlags = HideFlags.DontSave;
            terrainRoot.transform.SetParent(transform, false);
            terrainRoot.transform.localScale = Vector3.one * S;   // rock and its colliders at the world size
            PlaceTerrainRoot();
            var terrainMat = Own(new Material(solidShader) { name = "AG Terrain" });
            terrainMat.SetFloat("_Mat", 0); terrainMat.SetFloat("_Cull", (float)CullMode.Back);
            int nv = 0, made = 0;
            foreach (var c in chunks) if (c != null) nv += c.pos.Length;
            var allP = new Vector3[nv]; var allN = new Vector3[nv]; int off = 0;
            // OPT: the objects are made first, the colliders are cooked on worker threads, and then added (cheap)
            var madeObjects = new List<GameObject>(ids.Count);
            var madeMeshes = new List<Mesh>(ids.Count);
            foreach (var c in chunks)
            {
                if (c == null) continue;
                Array.Copy(c.pos, 0, allP, off, c.pos.Length); Array.Copy(c.nrm, 0, allN, off, c.nrm.Length); off += c.pos.Length;
                var mesh = new Mesh { name = $"Terrain {c.cx},{c.cy},{c.cz}" };
                if (c.pos.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(c.pos); mesh.SetNormals(c.nrm); mesh.SetColors(c.col); mesh.SetTriangles(c.tri, 0); mesh.RecalculateBounds();
                Own(mesh);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(terrainRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = terrainMat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
                madeObjects.Add(go); madeMeshes.Add(mesh);
                if (++made % 24 == 0) { Progress = 0.55f + 0.05f * made / Math.Max(1, ids.Count); if (!sync) yield return null; }
            }

            if (bakeCollidersOnWorkers && madeMeshes.Count > 0)
            {
                // Physics.BakeMesh is safe on worker threads. The MeshCollider below then finds the cooked data ready.
                var meshIds = new int[madeMeshes.Count];
                for (int i = 0; i < meshIds.Length; i++) meshIds[i] = madeMeshes[i].GetInstanceID();
                foreach (var s in Wait(() => Parallel.For(0, meshIds.Length, Po, i => Physics.BakeMesh(meshIds[i], false)), sync)) yield return s;
            }
            for (int i = 0; i < madeObjects.Count; i++)
            {
                madeObjects[i].AddComponent<MeshCollider>().sharedMesh = madeMeshes[i];
                if ((i + 1) % 24 == 0) { Progress = 0.6f + 0.05f * (i + 1) / Math.Max(1, madeObjects.Count); if (!sync) yield return null; }
            }

            // 4. shapes + population (single worker thread: they share the random stream)
            Mark("terrain objects"); Status = "Growing kelp and coral…"; Progress = 0.66f;
            var W = new WorldContent(lv);
            var B = new Dictionary<string, MeshBuilder>(); double tShapes = 0, tGarden = 0;
            foreach (var s in Wait(() =>
            {
                B["b0"] = Shapes.Chunk(1, 3, -1, lv); B["b1"] = Shapes.Chunk(7, 3, -1, lv); B["b2"] = Shapes.Chunk(13, 3, -1, lv); B["b3"] = Shapes.Chunk(22, 3, -1, lv);
                for (int i = 0; i < 3; i++) B["sp" + i] = Shapes.Sponge(i);
                B["co0"] = Shapes.Coral(0, lv > 1); B["co1"] = Shapes.Coral(1, lv > 1); B["co0L"] = Shapes.Coral(0, true); B["co1L"] = Shapes.Coral(1, true);
                var tips = new List<Vector4>(); B["tubes"] = Shapes.Tubes(tips);
                B["fluke"] = Shapes.Fluke(); B["ship"] = Shapes.Ship(); B["manta"] = Shapes.Manta(); B["fish"] = Shapes.Fish(); B["angler"] = Shapes.Angler(); B["jelly"] = Shapes.JellyBell();
                B["c0"] = Shapes.Chunk(3, 2, -1, lv); B["c1"] = Shapes.Chunk(11, 2, -1, lv); B["c2"] = Shapes.Chunk(29, 2, -1, lv);
                B["c3"] = Shapes.Chunk(5, 3, -1, lv); B["c4"] = Shapes.Chunk(17, 3, -1, lv); B["c5"] = Shapes.Chunk(41, 3, -1, lv); B["c6"] = Shapes.Chunk(9, 1, -1, lv);
                B["c3L"] = Shapes.Chunk(5, 2, 1, lv); B["c4L"] = Shapes.Chunk(17, 2, 1, lv); B["c5L"] = Shapes.Chunk(41, 2, 1, lv);
                B["glass"] = Shapes.GlassSponge(); B["chimney"] = Shapes.Chimney();
                for (int i = 0; i < 3; i++) B["basalt" + i] = Shapes.Basalt(i);
                for (int i = 0; i < 2; i++) B["crystal" + i] = Shapes.Crystals(i);
                tShapes = sw.Elapsed.TotalSeconds;
                var pop = new Populator(F, W, allP, allN) { TubeTips = tips };
                pop.Garden(); Progress = 0.76f; tGarden = sw.Elapsed.TotalSeconds;
                pop.Deep(); Progress = 0.8f;
            }, sync)) yield return s;

            // 5. skylight volume + ground map
            tm += $"shapes {tShapes:0.0}s, garden {tGarden - tShapes:0.0}s, "; Mark("deep+total populate"); Status = "Letting the light in…";
            byte[] vol = null; Color32[] gm = null; Color[] sm = null; const int GW = 1024, GH = 600, SW = 320, SH = 188;
            foreach (var s in Wait(() => { vol = BuildVolume(F, W.KelpAbs); gm = BuildGroundMap(GW, GH); sm = BuildSeabedMap(SW, SH); }, sync)) yield return s;
            volume = Own(new Texture3D(WorldContent.VX, WorldContent.VY, WorldContent.VZ, TextureFormat.RG16, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "AG Skylight" });
            volume.SetPixelData(vol, 0); volume.Apply(false, true);
            groundMap = Own(new Texture2D(GW, GH, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "AG Ground" });
            groundMap.SetPixels32(gm); groundMap.Apply(false, true);
            seabedMap = Own(new Texture2D(SW, SH, TextureFormat.RHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "AG Seabed Depth" });
            seabedMap.SetPixels(sm); seabedMap.Apply(false, true);
            F = null; chunks = null;

            // 6. meshes, materials and GPU layers
            Mark("volume+map"); Status = "Waking the creatures…"; Progress = 0.9f;
            var Ms = new Dictionary<string, Mesh>();
            foreach (var kv in B) Ms[kv.Key] = Own(kv.Value.ToMesh("AG " + kv.Key));
            Material SolidMat() { var m = Own(new Material(solidShader)); m.EnableKeyword("AG_INSTANCED"); m.SetFloat("_Cull", (float)CullMode.Off); return m; }
            Band MB(Mesh m, float a, float b) => new Band { mesh = m, minD = a, maxD = b, stride = 1 };
            void Layer(string name, CellList src, float margin, params Band[] bands)
            {
                if (src.Count == 0) return;
                var l = new GpuLayer(name, SolidMat(), src, "_AG_Inst", margin, false) { bands = bands };
                layers.Add(l);
            }
            for (int i = 0; i < 3; i++) Layer("rocks" + i, W.Chunks[i], 3, MB(Ms["c" + i], 0, 96));
            for (int i = 3; i < 6; i++) Layer("boulders" + i, W.Chunks[i], 3, MB(Ms["c" + i], 0, 40), MB(Ms["c" + i + "L"], 40, 150));
            Layer("pebbles", W.Chunks[6], 3, MB(Ms["c6"], 0, 30));
            for (int i = 0; i < 3; i++) Layer("sponges" + i, W.Props[i], 3, MB(Ms["sp" + i], 0, 110));
            Layer("coral0", W.Props[3], 3, MB(Ms["co0"], 0, 6), MB(Ms["co0L"], 6, 110));
            Layer("coral1", W.Props[4], 3, MB(Ms["co1"], 0, 6), MB(Ms["co1L"], 6, 130));
            Layer("tubes", W.Props[5], 3, MB(Ms["tubes"], 0, 110));
            Layer("glass", W.Glass, 4, MB(Ms["glass"], 0, 170));
            Layer("chimneys", W.Chimneys, 12, MB(Ms["chimney"], 0, 300));
            for (int i = 0; i < 3; i++) Layer("basalt" + i, W.Basalt[i], 6, MB(Ms["basalt" + i], 0, 220));
            for (int i = 0; i < 2; i++) Layer("crystals" + i, W.Crystals[i], 4, MB(Ms["crystal" + i], 0, 200));
            Layer("nodules", W.Nodules, 2, MB(Ms["c6"], 0, 40));
            var leafMat = Own(new Material(leafShader) { name = "AG Leaves" });
            if (W.LeavesBig.Count > 0)
                layers.Add(new GpuLayer("leaves", leafMat, W.LeavesBig, "_AG_Leaves", 5, true)
                {
                    farDist = 150,
                    bands = new[]
                    {
                        new Band { rows = 9, vertexCount = 48, stride = 1, minD = 0, maxD = 24, widthMul = 1 },
                        new Band { rows = 5, vertexCount = 24, stride = 1, minD = 24, maxD = 58, widthMul = 1 },
                        new Band { rows = 3, vertexCount = 12, stride = 2, minD = 58, maxD = 150, widthMul = 1.5f },
                    },
                });
            var smallMat = Own(new Material(leafShader) { name = "AG Ground Cover" });
            if (W.LeavesSmall.Count > 0)
                layers.Add(new GpuLayer("ground cover", smallMat, W.LeavesSmall, "_AG_Leaves", 1.5f, true)
                { farDist = 70, bands = new[] { new Band { rows = 3, vertexCount = 12, stride = 1, minD = 0, maxD = 70, widthMul = 1 } } });

            // set pieces and floating boulders (few instances, one call each)
            string[] solidNames = { "b0", "b1", "b2", "b3", null, null, null, null, null, null, "fluke", "ship" };
            for (int i = 0; i < 12; i++)
                if (solidNames[i] != null && W.Solids[i] != null && W.Solids[i].Count > 0)
                    batches.Add(new GpuBatch(SolidMat(), Ms[solidNames[i]], 0, W.Solids[i], 12, "_AG_Inst", 0));

            // OPT: every batch added from here on is a creature or a sprite (underwater only)
            firstCreatureBatch = batches.Count;

            // creatures
            var crMat = Own(new Material(creatureShader) { name = "AG Creatures" });
            var jellyMat = Own(new Material(creatureShader) { name = "AG Jellies", renderQueue = 3000 });
            jellyMat.SetFloat("_SrcBlend", (float)BlendMode.One); jellyMat.SetFloat("_DstBlend", (float)BlendMode.One); jellyMat.SetFloat("_ZWrite", 0);
            void Creature(Material m, Mesh mesh, List<float> d, int kind) { if (d.Count > 0) batches.Add(new GpuBatch(m, mesh, 0, d, 8, "_AG_Data", kind)); }
            Creature(crMat, Ms["fish"], W.Fish, 0); Creature(crMat, Ms["manta"], W.Mantas, 1); Creature(crMat, Ms["fish"], W.Lantern, 2);
            if (abyssalAnglers) Creature(crMat, Ms["angler"], W.Anglers, 3); Creature(crMat, Ms["fish"], W.Snailfish, 5); Creature(jellyMat, Ms["jelly"], W.Jellies, 4);

            // invisible physics bodies that follow the creatures, so the submarine cannot pass through them
            if (Application.isPlaying && creatureColliders)
            {
                var bodies = GetComponent<AbyssalCreatureColliders>();
                if (bodies == null) bodies = gameObject.AddComponent<AbyssalCreatureColliders>();
                bodies.Begin(this);
                bodies.Add(AbyssalCreatureColliders.Kind.Fish, W.Fish, Ms["fish"].bounds);
                bodies.Add(AbyssalCreatureColliders.Kind.Manta, W.Mantas, Ms["manta"].bounds);
                bodies.Add(AbyssalCreatureColliders.Kind.Lantern, W.Lantern, Ms["fish"].bounds);
                if (abyssalAnglers) bodies.Add(AbyssalCreatureColliders.Kind.Angler, W.Anglers, Ms["angler"].bounds);
                bodies.Add(AbyssalCreatureColliders.Kind.Snailfish, W.Snailfish, Ms["fish"].bounds);
                bodies.Add(AbyssalCreatureColliders.Kind.Jelly, W.Jellies, Ms["jelly"].bounds);
            }

            // invisible colliders on the rocks, coral and other solid pieces near the submarine (they are GPU-drawn, no objects)
            if (Application.isPlaying && propColliders)
            {
                var props = GetComponent<AbyssalPropColliders>();
                if (props == null) props = gameObject.AddComponent<AbyssalPropColliders>();
                props.Begin();
                for (int i = 0; i < 3; i++) props.Add(W.Chunks[i], Ms["c" + i]);
                for (int i = 3; i < 6; i++) props.Add(W.Chunks[i], Ms["c" + i + "L"]);   // the simpler far mesh: same shape, cheaper
                for (int i = 0; i < 3; i++) props.Add(W.Props[i], Ms["sp" + i]);
                props.Add(W.Props[3], Ms["co0L"]); props.Add(W.Props[4], Ms["co1L"]); props.Add(W.Props[5], Ms["tubes"]);
                props.Add(W.Glass, Ms["glass"]); props.Add(W.Chimneys, Ms["chimney"]);
                for (int i = 0; i < 3; i++) props.Add(W.Basalt[i], Ms["basalt" + i]);
                for (int i = 0; i < 2; i++) props.Add(W.Crystals[i], Ms["crystal" + i]);
                // the floating boulders, the whale fluke and the shipwreck (same names as the set pieces above)
                for (int i = 0; i < 12; i++) if (solidNames[i] != null) props.Add(W.Solids[i], Ms[solidNames[i]]);
            }

            // sprites
            void Sprite(List<float> d, int fpi, int kind, int verts)
            {
                if (d.Count == 0) return;
                var m = Own(new Material(spriteShader) { name = "AG Sprites " + kind });
                m.EnableKeyword("AG_K" + kind);
                batches.Add(new GpuBatch(m, null, verts, d, fpi, "_AG_Data", kind));
            }
            Sprite(W.Bubbles, 8, 0, 6); Sprite(W.Glints, 8, 1, 6); Sprite(new List<float>(W.Snow), 4, 2, 6); Sprite(W.Smoke, 8, 3, 6); Sprite(W.Glows, 8, 4, 6);
            if (abyssalAnglers) Sprite(W.Anglers, 8, 5, 6);   // their glowing lures
            Sprite(W.Jellies, 8, 6, 480);                      // jellyfish tentacles (8 per jelly x 10 segments x 6 verts)
            backdropMat = Own(new Material(backdropShader)); raysMat = Own(new Material(raysShader));

            Shader.SetGlobalTexture("_AG_Vol", volume);
            Shader.SetGlobalVector("_AG_VolMin", WorldContent.VolMin);
            Shader.SetGlobalVector("_AG_VolInv", new Vector4(1f / (WorldContent.VX * WorldContent.VCell), 1f / (WorldContent.VY * WorldContent.VCell), 1f / (WorldContent.VZ * WorldContent.VCell), 0));
            Shader.SetGlobalTexture("_AG_GroundMap", groundMap);
            Shader.SetGlobalTexture("_AG_SeabedMap", seabedMap);
            Shader.SetGlobalVector("_AG_MapST", new Vector4(Layout.OX, Layout.OZ, 1f / (Layout.CX * Layout.CN * Layout.VS), 1f / 400f));

            VentLights.AddRange(W.VentLights);
            foreach (var v in W.ViewPos) ViewPos.Add(Layout.ToWorld(v));
            foreach (var v in W.ViewLook) ViewLook.Add(Layout.ToWorld(v));
            viewOrigin = Layout.Origin;
            ViewName.AddRange(W.ViewName);
            long inst = 0; foreach (var l in layers) inst += l.Count;
            Stats = $"{made} terrain chunks, {allP.Length / 1000}k terrain vertices, {W.LeavesBig.Count / 1000 + W.LeavesSmall.Count / 1000}k leaves, {inst / 1000}k instances, built in {Time.realtimeSinceStartup - t0:0.0} s";
            Mark("gpu layers"); Debug.Log("[Abyssal Garden] " + Stats + " | " + tm);
            GC.Collect();
            Progress = 1; Status = ""; Ready = true; Building = false;
            if (diver != null && ViewPos.Count > 0) GoToView(Mathf.Clamp(startView, 0, ViewPos.Count - 1));
            if (diver != null) diver.Frozen = false;
        }

        /// <summary>Skylight volume (r openness, g skylight): sunlight propagated down through rock and kelp.</summary>
        static byte[] BuildVolume(DensityField F, float[] kelpAbs)
        {
            int VX = WorldContent.VX, VY = WorldContent.VY, VZ = WorldContent.VZ;
            var vol = new byte[VX * VY * VZ * 2];
            var Lp = new float[VX * VZ]; var Ln = new float[VX * VZ]; var tmp = new float[VX * VZ];
            for (int i = 0; i < Lp.Length; i++) Lp[i] = 1;
            int gi0 = Mathf.RoundToInt((WorldContent.VolMin.x - Layout.OX) / Layout.VS), gj0 = Mathf.RoundToInt((WorldContent.VolMin.y - Layout.OY) / Layout.VS), gk0 = Mathf.RoundToInt((WorldContent.VolMin.z - Layout.OZ) / Layout.VS);
            var dens = new float[VX * VZ];
            for (int y = VY - 1; y >= 0; y--)
            {
                int yy = y;
                Parallel.For(0, VZ, Po, z =>
                {
                    for (int x = 0; x < VX; x++)
                    {
                        int i = gi0 + x * 2, j = gj0 + yy * 2, k = gk0 + z * 2; float d = 0;
                        for (int c = 0; c < 8; c++) d += F.Voxel(i + (c & 1), j + ((c >> 1) & 1), k + (c >> 2));
                        dens[x + VX * z] = d * 0.125f;
                    }
                });
                for (int z = 0; z < VZ; z++) for (int x = 0; x < VX; x++) { int i = x + VX * z; tmp[i] = (Lp[x > 0 ? i - 1 : i] + 2 * Lp[i] + Lp[x < VX - 1 ? i + 1 : i]) * 0.25f; }
                for (int z = 0; z < VZ; z++)
                    for (int x = 0; x < VX; x++)
                    {
                        int i = x + VX * z;
                        float b = (tmp[z > 0 ? i - VX : i] + 2 * tmp[i] + tmp[z < VZ - 1 ? i + VX : i]) * 0.25f;
                        float d = dens[i]; int o = x + VX * (y + VY * z);
                        Ln[i] = b * M.Clamp(0.5f - d / 1.5f, 0, 1) * (1 - Mathf.Min(kelpAbs[o], 0.5f));
                        vol[o * 2] = (byte)(M.Clamp(0.5f - d / 12, 0, 1) * 255);
                        vol[o * 2 + 1] = (byte)(Mathf.Min(1, b) * 255);
                    }
                var t = Lp; Lp = Ln; Ln = t;
            }
            return vol;
        }

        /// <summary>Ground map over the whole world: r magenta cover, b purple zone, a sand.</summary>
        /// <summary>
        /// Seabed depth map for the sea surface: how deep the water is (design units, 0 = the rock reaches the surface)
        /// under each point of the ground map's area. Found from the terrain formula itself, so it matches the seabed.
        /// </summary>
        static Color[] BuildSeabedMap(int w, int h)
        {
            var px = new Color[w * h];
            float sx = Layout.CX * Layout.CN * Layout.VS, sz = 400;
            const float maxDepth = 100f, step = 2f;   // deeper than this all looks the same (deep blue)
            Parallel.For(0, h, Po, j =>
            {
                for (int i = 0; i < w; i++)
                {
                    float x = Layout.OX + (i + 0.5f) / w * sx, z = Layout.OZ + (j + 0.5f) / h * sz;
                    float depth = maxDepth;
                    for (float y = 2f; y > -maxDepth; y -= step)
                    {
                        if (Density.Eval(x, y, z) <= 0f) continue;
                        float lo = y, hi = y + step;                 // rock at lo, water at hi: find the top in between
                        for (int k = 0; k < 5; k++) { float m = (lo + hi) * 0.5f; if (Density.Eval(x, m, z) > 0f) lo = m; else hi = m; }
                        depth = Math.Max(0f, -hi);
                        break;
                    }
                    px[i + w * j] = new Color(depth, 0f, 0f, 1f);
                }
            });
            return px;
        }

        static Color32[] BuildGroundMap(int w, int h)
        {
            var px = new Color32[w * h];
            float sx = Layout.CX * Layout.CN * Layout.VS, sz = 400;
            Parallel.For(0, h, Po, j =>
            {
                for (int i = 0; i < w; i++)
                {
                    float x = Layout.OX + (i + 0.5f) / w * sx, z = Layout.OZ + (j + 0.5f) / h * sz;
                    px[i + w * j] = new Color32((byte)(Layout.MagAt(x, z) * 255), 0, (byte)(Layout.ZoneP(x, z) * 255), (byte)(M.SS(0.42f, 0.6f, Noise.Fbm(x * 0.04f, 3, z * 0.04f, 3)) * 255));
                }
            });
            return px;
        }

        // ---------------------------------------------------------------- per frame
        [NonSerialized] public float timeOverride = -1; // tests: freeze the animation at a fixed time
        float Now => timeOverride >= 0 ? timeOverride : Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

        void UpdateWater(float t)
        {
            if (waterRT == null || bakeMat == null) return;
            bakeMat.SetVector("_AG_WaterTime", new Vector4(t, 0, 0, 0));
            Graphics.Blit(null, waterRT, bakeMat, 1);
        }

        void Update()
        {
            SyncOrigin();
            if (!Ready || !Application.isPlaying) return;
            if (diver == null) return;
            for (int i = 0; i < ViewKeys.Length && i < ViewPos.Count; i++) if (InputBridge.Pressed(ViewKeys[i])) GoToView(i);
        }

        public void GoToView(int i)
        {
            if (i < 0 || i >= ViewPos.Count) return;
            if (diver != null) diver.Teleport(ViewPos[i], ViewLook[i]);
            if (hud != null) hud.ShowView(ViewName[i]);
        }

        void OnBeginCamera(ScriptableRenderContext ctx, Camera cam) => DrawFor(cam);
        void OnPreCullCamera(Camera cam) { if (GraphicsSettings.currentRenderPipeline == null) DrawFor(cam); }

        // The Sea Surface settings from the Inspector -> the surface shader (colours linear, lengths in world metres).
        void SetSurfaceLook()
        {
            surfaceMat.SetColor("_AG_SurfShallow", shallowWaterColour.linear);
            surfaceMat.SetColor("_AG_SurfMid", midWaterColour.linear);
            surfaceMat.SetColor("_AG_SurfDeep", deepWaterColour.linear);
            surfaceMat.SetVector("_AG_SurfDepths", new Vector4(Mathf.Max(0.1f, midWaterDepth), Mathf.Max(midWaterDepth + 0.1f, deepWaterDepth), waterClarity, waterColourStrength));
            surfaceMat.SetVector("_AG_SurfWave", new Vector4(waveHeight, waveLength, waveSpeed, surfaceFoam));
            surfaceMat.SetVector("_AG_SurfGrid", new Vector4(SurfaceCells, 900f, 0f, 0f));
            Material sky = RenderSettings.skybox;
            Cubemap skyCube = sky != null && sky.HasProperty("_Tex") ? sky.GetTexture("_Tex") as Cubemap : null;
            if (skyCube != null) surfaceMat.SetTexture("_AG_SkyCube", skyCube);
            float skyTurn = skyCube != null && sky.HasProperty("_Rotation") ? sky.GetFloat("_Rotation") * Mathf.Deg2Rad : 0f;
            float skyBright = skyCube != null && sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure") : 1f;
            surfaceMat.SetVector("_AG_SkyParams", new Vector4(skyTurn, skyBright, skyReflection, skyCube != null ? 1f : 0f));
        }

        void DrawFor(Camera cam)
        {
            if (cam == null) return;
            OceanAtmosphere.SunFadesFrom = sunFadesFrom; OceanAtmosphere.SunGoneAt = sunGoneAt;
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (skipRenderTextureCameras && cam.targetTexture != null) return;   // OPT: instrument-screen cameras
            if (!Ready) { DrawEarlySurface(cam); return; }
            SyncOrigin();
            if (Time.frameCount != lastWaterFrame) { lastWaterFrame = Time.frameCount; UpdateWater(Now); }
            Shader.SetGlobalTexture("_AG_Detail", detailRT); Shader.SetGlobalTexture("_AG_Water", waterRT);
            Shader.SetGlobalTexture("_AG_Vol", volume); Shader.SetGlobalTexture("_AG_GroundMap", groundMap);
            if (seabedMap != null) Shader.SetGlobalTexture("_AG_SeabedMap", seabedMap);
            bool lamp = diver != null && diver.cam == cam ? diver.lampOn : previewLamp;
            float power = diver != null ? diver.lampPower : 2.6f;
            float det = Det;
            OceanAtmosphere.Apply(cam, Now, det, lamp, power, VentLights);
            if (!bridgeLooked) { lightBridge = GetComponent<SubmarineLightBridge>(); bridgeLooked = true; }
            if (lightBridge != null && lightBridge.isActiveAndEnabled) lightBridge.ApplyGlobals(); // a host submarine's lights
            Shader.SetGlobalInteger("_AG_RaySteps", lightShaftSteps);
            Shader.SetGlobalFloat("_AG_ClipAboveWater", hideAboveWater ? 1f : 0f);
            CullingPlanes(cam, planes);
            int layer = gameObject.layer;
            bool underwater = Layout.DesignY(cam.transform.position.y) < 0;

            // OPT: from above the sea, plants and props are drawn at a shorter distance...
            float layerDet = underwater ? det : det * aboveWaterDrawScale;
            foreach (var l in layers) l.Draw(cam, planes, layerDet, layer);
            // ...and the creatures, bubbles and jellies are not drawn at all (you can't see them from the air)
            int batchCount = (!underwater && hideCreaturesAboveWater) ? Mathf.Min(firstCreatureBatch, batches.Count) : batches.Count;
            for (int i = 0; i < batchCount; i++) batches[i].Draw(cam, layer);

            var big = new Bounds(cam.transform.position, Vector3.one * 4000);
            if (backdrop == BackdropMode.Always || (backdrop == BackdropMode.UnderwaterOnly && underwater))
                Graphics.RenderPrimitives(new RenderParams(backdropMat) { worldBounds = big, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, 3, 1);
            if (drawWaterSurface)
            {
                SetSurfaceLook();
                Graphics.RenderPrimitives(new RenderParams(surfaceMat) { worldBounds = big, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, SurfaceCells * SurfaceCells * 6, 1);
            }
            if (drawLightShafts && underwater)
                Graphics.RenderPrimitives(new RenderParams(raysMat) { worldBounds = big, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, 3, 1);
        }

        // While the world is still being built: only the sea surface, and only for a camera above the water
        // (the helicopter). So the sea is there from the first frame instead of popping in when the build ends.
        void DrawEarlySurface(Camera cam)
        {
            if (!Building || !drawWaterSurface || surfaceMat == null || waterRT == null) return;
            if (Layout.DesignY(cam.transform.position.y) < 0) return;   // underwater needs the finished world (light volume)
            SyncOrigin();
            if (Time.frameCount != lastWaterFrame) { lastWaterFrame = Time.frameCount; UpdateWater(Now); }
            Shader.SetGlobalTexture("_AG_Detail", detailRT); Shader.SetGlobalTexture("_AG_Water", waterRT);
            OceanAtmosphere.Apply(cam, Now, Det, false, 2.6f, VentLights);
            Shader.SetGlobalFloat("_AG_ClipAboveWater", hideAboveWater ? 1f : 0f);
            SetSurfaceLook();
            var big = new Bounds(cam.transform.position, Vector3.one * 4000);
            Graphics.RenderPrimitives(new RenderParams(surfaceMat) { worldBounds = big, camera = cam, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, SurfaceCells * SurfaceCells * 6, 1);
        }

        // ---------------------------------------------------------------- moving the world
        /// <summary>
        /// The whole garden (rock, kelp, stones, creatures, lights, depth zones) follows this object's POSITION:
        /// world = design * Scale + Origin. Rotating or scaling the object is not supported (use World Scale for the size).
        /// </summary>
        void SyncOrigin()
        {
            Vector3 o = transform.position;
            Layout.Origin = o;
            Shader.SetGlobalVector("_AG_Origin", new Vector4(o.x, o.y, o.z, 0));

            if (o != viewOrigin && ViewPos.Count > 0)
            {
                Vector3 d = o - viewOrigin;
                for (int i = 0; i < ViewPos.Count; i++) ViewPos[i] += d;
                for (int i = 0; i < ViewLook.Count; i++) ViewLook[i] += d;
            }
            viewOrigin = o;
            PlaceTerrainRoot();

            if (!warnedRotation && (transform.rotation != Quaternion.identity || transform.lossyScale != Vector3.one))
            {
                warnedRotation = true;
                Debug.LogWarning("[Abyssal Garden] The garden only follows the Abyssal World object's POSITION. Rotation and scale are ignored " +
                                 "(the rock is kept upright; change the size with World Scale in AbyssalWorldSettings).", this);
            }

#if UNITY_EDITOR
            // Remember the position in the settings asset, so the main scene's tools know it before this scene loads.
            if (!Application.isPlaying && sizeSettings != null && sizeSettings.worldOrigin != o)
            {
                sizeSettings.worldOrigin = o;
                UnityEditor.EditorUtility.SetDirty(sizeSettings);
            }
#endif
        }

        // The rock's GameObjects sit at the origin, upright, at World Scale, whatever the parent's rotation / scale.
        void PlaceTerrainRoot()
        {
            if (terrainRoot == null) return;
            var t = terrainRoot.transform;
            // only when it changed: moving the rock moves all its Mesh Colliders, which is not free
            if (t.position != transform.position || t.rotation != Quaternion.identity)
                t.SetPositionAndRotation(transform.position, Quaternion.identity);
            Vector3 ps = transform.lossyScale;
            float S = Layout.Scale;
            Vector3 local = new Vector3(S / NonZero(ps.x), S / NonZero(ps.y), S / NonZero(ps.z));
            if (t.localScale != local) t.localScale = local;
        }
        static float NonZero(float v) => Mathf.Abs(v) < 1e-6f ? 1e-6f : v;

        // VR: one frustum wide enough for both eyes (plus 10%), never narrower than the camera's own.
        static void CullingPlanes(Camera cam, Plane[] planes)
        {
            if (cam.stereoEnabled)
            {
                Matrix4x4 a = cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left);
                Matrix4x4 b = cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right);
                Matrix4x4 c = cam.projectionMatrix;

                if (a.m32 < -0.5f && b.m32 < -0.5f)
                {
                    float l = Mathf.Min(
                        (a.m02 - 1) / a.m00,
                        (b.m02 - 1) / b.m00,
                        (c.m02 - 1) / c.m00
                    );

                    float r = Mathf.Max(
                        (a.m02 + 1) / a.m00,
                        (b.m02 + 1) / b.m00,
                        (c.m02 + 1) / c.m00
                    );

                    float d = Mathf.Min(
                        (a.m12 - 1) / a.m11,
                        (b.m12 - 1) / b.m11,
                        (c.m12 - 1) / c.m11
                    );

                    float u = Mathf.Max(
                        (a.m12 + 1) / a.m11,
                        (b.m12 + 1) / b.m11,
                        (c.m12 + 1) / c.m11
                    );

                    float n = cam.nearClipPlane;
                    float k = n * 1.1f;

                    Matrix4x4 combinedFrustum = Matrix4x4.Frustum(
                        l * k,
                        r * k,
                        d * k,
                        u * k,
                        n,
                        cam.farClipPlane
                    ) * cam.worldToCameraMatrix;

                    GeometryUtility.CalculateFrustumPlanes(combinedFrustum, planes);
                    return;
                }
            }

            GeometryUtility.CalculateFrustumPlanes(cam, planes);
        }
    }
}