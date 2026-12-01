// Builds the whole world procedurally (on worker threads where it can) and draws it for every camera.
// Put it on one GameObject in the scene (the "Abyssal Garden > Create Scene" menu does this for you).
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

        [Header("Scene")]
        public bool buildOnPlay = true;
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

        [Header("Physics")]
        [Tooltip("Gives the fish schools, mantas, jellyfish and other creatures invisible Rigidbodies, so the submarine cannot pass through them.")]
        public bool creatureColliders = true;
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
        Texture2D groundMap; Texture3D volume;
        readonly Plane[] planes = new Plane[6];
        SubmarineLightBridge lightBridge; bool bridgeLooked;
        int lastWaterFrame = -1;
        float Det => (detail == Detail.High ? 1f : detail == Detail.Medium ? 0.85f : 0.7f) * drawDistance;

        // ---------------------------------------------------------------- lifecycle
        void OnValidate()
        {
            if (sizeSettings == null) sizeSettings = Resources.Load<AbyssalWorldSettings>("AbyssalWorldSettings");
            worldScaleInUse = Layout.Scale;
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            Camera.onPreCull += OnPreCullCamera;
        }

        void OnDisable()
        {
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
                if (diver != null) diver.lampOn = ViewPos[i].y < -150 * Layout.Scale;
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

            Ready = false;
            foreach (var l in layers) l.Dispose(); layers.Clear();
            foreach (var b in batches) b.Dispose(); batches.Clear();
            foreach (var o in owned) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            owned.Clear();
            if (terrainRoot != null) { if (Application.isPlaying) Destroy(terrainRoot); else DestroyImmediate(terrainRoot); }
            terrainRoot = null; detailRT = waterRT = null; groundMap = null; volume = null;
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
            Layout.RefreshScale();
            float S = Layout.Scale; worldScaleInUse = S;
            Shader.SetGlobalFloat("_AG_Scale", S);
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
                Parallel.For(0, ids.Count, i => { chunks[i] = F.Mesh(ids[i]); if (chunks[i] != null) F.Shade(chunks[i]); Progress = 0.4f + 0.15f * Interlocked.Increment(ref done) / ids.Count; });
            }, sync)) yield return s;

            // 3. terrain objects with colliders
            Mark("meshing"); Status = "Raising the cliffs…";
            terrainRoot = new GameObject("Abyssal Terrain");
            if (!Application.isPlaying) terrainRoot.hideFlags = HideFlags.DontSave;
            terrainRoot.transform.SetParent(transform, false);
            terrainRoot.transform.localScale = Vector3.one * S;   // rock and its colliders at the world size
            var terrainMat = Own(new Material(solidShader) { name = "AG Terrain" });
            terrainMat.SetFloat("_Mat", 0); terrainMat.SetFloat("_Cull", (float)CullMode.Back);
            int nv = 0, made = 0;
            foreach (var c in chunks) if (c != null) nv += c.pos.Length;
            var allP = new Vector3[nv]; var allN = new Vector3[nv]; int off = 0;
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
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
                if (++made % 24 == 0) { Progress = 0.55f + 0.1f * made / Math.Max(1, ids.Count); if (!sync) yield return null; }
            }

            // 4. shapes + population (single worker thread: they share the random stream)
            Mark("terrain objects"); Status = "Growing kelp and coral…"; Progress = 0.66f;
            var W = new WorldContent(lv);
            float beachCoral = BeachLayer.DensityOf(BeachLayer.Kind.Coral), beachPlants = BeachLayer.DensityOf(BeachLayer.Kind.Plants);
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
                // the garden's own plants, rocks, fish and set pieces stay out of the tropical bay (wherever it was moved)
                WorldContent.Keep = (x, y, z) => !Layout.NearBeach(x, z, 10) || Layout.BeachBlendAt(x, z) < 0.3f;
                try { pop.Garden(); } finally { WorldContent.Keep = null; }
                Progress = 0.76f; tGarden = sw.Elapsed.TotalSeconds;
                pop.Deep(); Progress = 0.8f;
                pop.Beach(beachCoral, beachPlants);   // coral, seagrass, rocks and fish in the tropical bay
            }, sync)) yield return s;

            // 5. skylight volume + ground map
            tm += $"shapes {tShapes:0.0}s, garden {tGarden - tShapes:0.0}s, "; Mark("deep+total populate"); Status = "Letting the light in…";
            byte[] vol = null; Color32[] gm = null; const int GW = 1024, GH = 600;
            foreach (var s in Wait(() => { vol = BuildVolume(F, W.KelpAbs); gm = BuildGroundMap(GW, GH); }, sync)) yield return s;
            volume = Own(new Texture3D(WorldContent.VX, WorldContent.VY, WorldContent.VZ, TextureFormat.RG16, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "AG Skylight" });
            volume.SetPixelData(vol, 0); volume.Apply(false, true);
            groundMap = Own(new Texture2D(GW, GH, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "AG Ground" });
            groundMap.SetPixels32(gm); groundMap.Apply(false, true);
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

            // sprites
            void Sprite(List<float> d, int fpi, int kind, int verts)
            {
                if (d.Count == 0) return;
                var m = Own(new Material(spriteShader) { name = "AG Sprites " + kind });
                m.EnableKeyword("AG_K" + kind);
                batches.Add(new GpuBatch(m, null, verts, d, fpi, "_AG_Data", kind));
            }
            Sprite(W.Bubbles, 8, 0, 6); Sprite(W.Glints, 8, 1, 6); Sprite(new List<float>(W.Snow), 4, 2, 6); Sprite(W.Smoke, 8, 3, 6); Sprite(W.Glows, 8, 4, 6);
            if (abyssalAnglers) Sprite(W.Anglers, 8, 5, 6);   // their glowing lures Sprite(W.Jellies, 8, 6, 480);
            surfaceMat = Own(new Material(surfaceShader)); backdropMat = Own(new Material(backdropShader)); raysMat = Own(new Material(raysShader));

            Shader.SetGlobalTexture("_AG_Vol", volume);
            Shader.SetGlobalVector("_AG_VolMin", WorldContent.VolMin);
            Shader.SetGlobalVector("_AG_VolInv", new Vector4(1f / (WorldContent.VX * WorldContent.VCell), 1f / (WorldContent.VY * WorldContent.VCell), 1f / (WorldContent.VZ * WorldContent.VCell), 0));
            Shader.SetGlobalTexture("_AG_GroundMap", groundMap);
            Shader.SetGlobalVector("_AG_MapST", new Vector4(Layout.OX, Layout.OZ, 1f / (Layout.CX * Layout.CN * Layout.VS), 1f / 400f));

            VentLights.AddRange(W.VentLights);
            foreach (var v in W.ViewPos) ViewPos.Add(v * S);
            foreach (var v in W.ViewLook) ViewLook.Add(v * S);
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
                Parallel.For(0, VZ, z =>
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
        static Color32[] BuildGroundMap(int w, int h)
        {
            var px = new Color32[w * h];
            float sx = Layout.CX * Layout.CN * Layout.VS, sz = 400;
            Parallel.For(0, h, j =>
            {
                for (int i = 0; i < w; i++)
                {
                    float x = Layout.OX + (i + 0.5f) / w * sx, z = Layout.OZ + (j + 0.5f) / h * sz;
                    // r magenta cover, g tropical beach sand, b purple zone, a sand (ripples)
                    float beach = Layout.NearBeach(x, z) ? Layout.BeachBlendAt(x, z) : 0;
                    float sand = Mathf.Max(M.SS(0.42f, 0.6f, Noise.Fbm(x * 0.04f, 3, z * 0.04f, 3)), beach);
                    float keep = 1 - beach;   // no magenta cover / purple tint on the bay's sand
                    px[i + w * j] = new Color32((byte)(Layout.MagAt(x, z) * keep * 255), (byte)(beach * 255), (byte)(Layout.ZoneP(x, z) * keep * 255), (byte)(sand * 255));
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
            if (!Ready || !Application.isPlaying) return;
            if (diver == null) return;
            KeyCode[] keys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0, KeyCode.Minus };
            for (int i = 0; i < keys.Length && i < ViewPos.Count; i++) if (InputBridge.Pressed(keys[i])) GoToView(i);
        }

        public void GoToView(int i)
        {
            if (i < 0 || i >= ViewPos.Count) return;
            if (diver != null) diver.Teleport(ViewPos[i], ViewLook[i]);
            if (hud != null) hud.ShowView(ViewName[i]);
        }

        void OnBeginCamera(ScriptableRenderContext ctx, Camera cam) => DrawFor(cam);
        void OnPreCullCamera(Camera cam) { if (GraphicsSettings.currentRenderPipeline == null) DrawFor(cam); }

        void DrawFor(Camera cam)
        {
            if (!Ready || cam == null) return;
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (Time.frameCount != lastWaterFrame) { lastWaterFrame = Time.frameCount; UpdateWater(Now); }
            Shader.SetGlobalTexture("_AG_Detail", detailRT); Shader.SetGlobalTexture("_AG_Water", waterRT);
            Shader.SetGlobalTexture("_AG_Vol", volume); Shader.SetGlobalTexture("_AG_GroundMap", groundMap);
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
            foreach (var l in layers) l.Draw(cam, planes, det, layer);
            foreach (var b in batches) b.Draw(cam, layer);
            var big = new Bounds(cam.transform.position, Vector3.one * 4000);
            bool underwater = cam.transform.position.y < 0;
            if (backdrop == BackdropMode.Always || (backdrop == BackdropMode.UnderwaterOnly && underwater))
                Graphics.RenderPrimitives(new RenderParams(backdropMat) { worldBounds = big, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, 3, 1);
            if (drawWaterSurface)
                Graphics.RenderPrimitives(new RenderParams(surfaceMat) { worldBounds = big, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, 6, 1);
            if (drawLightShafts && underwater)
                Graphics.RenderPrimitives(new RenderParams(raysMat) { worldBounds = big, camera = cam, layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, MeshTopology.Triangles, 3, 1);
        }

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