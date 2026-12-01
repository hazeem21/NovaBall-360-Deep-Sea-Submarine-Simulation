using System;
using System.Collections.Generic;
using System.IO;
using AbyssalGarden;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

/// <summary>
/// EDITOR-ONLY:  Abyssal Garden > Build Tropical Beach
///
/// Builds the ABOVE-WATER part of the tropical bay on the right side of the world, beyond the Blue Hole:
///   Beach_Environment
///     Beach_Sand_Terrain       sand / dunes / hills / rocky headlands (URP Lit, mesh tiles + MeshColliders)
///     Beach_PalmTrees          palm trees along the coast (LOD Groups, GPU instancing, trunk colliders)
///     Beach_Vegetation         tropical bushes, ferns and grass (LOD Groups / combined grass tiles)
///     Beach_RockFormations     rocky points, shoreline boulders (some half in the water), scattered rocks, rocks in the shallows
///     Beach_ShallowWater       the turquoise tint of the bay's water (BeachShallowWater) - the ocean itself stays the one ocean
///     Beach_Underwater_Coral   how much coral / sponge reef grows on the bay's seabed (BeachLayer)
///     Beach_Underwater_Plants  how much seagrass grows on the bay's sand (BeachLayer)
///     Beach_Underwater_Fish    schools of reef fish (OceanViz species) that live in the bay
///
/// The UNDERWATER seabed of the bay is part of the Abyssal world's own terrain (Layout.BeachHeight), so it gets the same
/// caustics, sun rays and water as the rest of the sea and joins the existing seabed without seams. This tool builds the
/// land from the very same height function, so land and seabed meet exactly at the waterline (under the waves).
/// Generated textures, materials and meshes are saved in Assets/AbyssalGarden/Beach. Running it again rebuilds everything.
/// </summary>
public static class TropicalBeachBuilder
{
    const string Root = "Assets/AbyssalGarden/Beach";
    const string TexDir = Root + "/Textures", MatDir = Root + "/Materials", MeshDir = Root + "/Meshes";
    const string RootName = "Beach_Environment";

    // The land is built over this area (design units, like Layout): the bay, the headlands and the hills behind.
    const float X0 = 396, X1 = 720, Z0 = -262, Z1 = 278;
    const float WaterCut = -0.35f;   // the land mesh ends this far (world m) below sea level; the Abyssal seabed takes over

    static float S;                  // World Scale (design -> world metres)
    static Random rng;

    // ================================================================ menu
    [MenuItem("Abyssal Garden/Build Tropical Beach")]
    static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!EditorUtility.DisplayDialog("Tropical beach",
                $"Build the tropical beach in '{scene.name}'?\n\n" +
                $"It is built where '{RootName}' is now (the first time: beyond the Blue Hole). Its underwater seabed always follows that object.\n\n" +
                "The garden, the Blue Hole, the trench, the ocean and the fish are not changed. A beach built before is replaced.",
                "Build beach", "Cancel")) return;

        Layout.RefreshScale();
        S = Layout.Scale;   // needed from the first step on: the sand colour map is painted from the ground height
        rng = new Random(2027);
        try
        {
            CreateFolder(TexDir); CreateFolder(MatDir); CreateFolder(MeshDir);

            Progress("Painting the sand", 0.02f);
            var tex = MakeTextures();
            var mats = MakeMaterials(tex);

            // The beach is built in its own frame (root at the origin), then put back where the old one was moved to.
            GameObject old = GameObject.Find(RootName);
            Vector3 keepPos = Vector3.zero; Quaternion keepRot = Quaternion.identity;
            if (old != null) { keepPos = old.transform.position; keepRot = old.transform.rotation; Undo.DestroyObjectImmediate(old); }
            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Tropical beach");
            Layout.RefreshScale();
            S = Layout.Scale;   // reads the beach frame again: the new root at the origin, so the fish spots are checked in its own frame

            AssetDatabase.StartAssetEditing();
            try
            {
                Progress("Shaping the coast", 0.25f);
                BuildTerrain(Child(root, "Beach_Sand_Terrain"), mats["Sand"]);
                Progress("Planting palm trees", 0.45f);
                BuildPalms(Child(root, "Beach_PalmTrees"), mats["Bark"], mats["Frond"]);
                Progress("Growing tropical plants", 0.6f);
                BuildVegetation(Child(root, "Beach_Vegetation"), mats["Leaves"], mats["Fern"], mats["Grass"]);
                Progress("Placing rocks", 0.75f);
                BuildRocks(Child(root, "Beach_RockFormations"), mats["Rock"]);
            }
            finally { AssetDatabase.StopAssetEditing(); }

            Progress("Tinting the shallows", 0.85f);
            var water = Child(root, "Beach_ShallowWater");
            water.transform.position = new Vector3(520 * S, 0, Layout.BeachZC * S);
            water.AddComponent<BeachShallowWater>();
            var coral = Child(root, "Beach_Underwater_Coral");
            coral.AddComponent<BeachLayer>().kind = BeachLayer.Kind.Coral;
            var plants = Child(root, "Beach_Underwater_Plants");
            plants.AddComponent<BeachLayer>().kind = BeachLayer.Kind.Plants;

            Progress("Bringing in the reef fish", 0.9f);
            int fish = BuildFish(Child(root, "Beach_Underwater_Fish"));
            root.transform.SetPositionAndRotation(keepPos, keepRot);
            Layout.RefreshScale();

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            FrameBeach();
            EditorUtility.DisplayDialog("Tropical beach",
                $"The tropical beach is built under '{RootName}' ({fish} reef fish).\n\n" +
                "Its seabed, coral, seagrass and small fish schools are part of the Abyssal world and appear when you press Play.\n\n" +
                "Press Ctrl+S to save the scene.", "OK");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Tropical beach", "Something went wrong:\n\n" + e.Message + "\n\nThe Console has the details.", "OK");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }

    static void Progress(string what, float p) => EditorUtility.DisplayProgressBar("Tropical beach", what + "…", p);

    static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        return go;
    }

    static void FrameBeach()
    {
        var view = SceneView.lastActiveSceneView;
        if (view == null) return;
        float x = 600 * S, z = Layout.BeachZC * S;
        var root = GameObject.Find(RootName); var t = root != null ? root.transform : null;
        Vector3 at = new Vector3(x - 30 * S, H(x - 30 * S, z) + 5 * S, z); Quaternion look = Quaternion.Euler(18, -90, 0);
        if (t != null) { at = t.TransformPoint(at); look = t.rotation * look; }
        view.LookAt(at, look, 120 * S);
    }

    // ================================================================ the shape (same function as the Abyssal seabed)
    /// <summary>Ground height (world m) at world x, z. Sinks into the sea at the far edges of the land area.</summary>
    static float H(float xw, float zw)
    {
        float xd = xw / S, zd = zw / S;
        float h = Layout.BeachHeight(xd, zd);
        // beyond the Abyssal world's lattice the land slopes down into the open sea (no hard edge)
        float edge = M.SS(225, 262, Mathf.Abs(zd - Layout.BeachZC)) + M.SS(690, 718, xd);
        if (h > 0) h -= Mathf.Min(1f, edge) * (h + 4);
        return h * S;
    }

    static Vector3 Normal(float xw, float zw)
    {
        float e = 0.6f * S;
        return new Vector3(H(xw - e, zw) - H(xw + e, zw), 2 * e, H(xw, zw - e) - H(xw, zw + e)).normalized;
    }

    /// <summary>Signed distance (design units) from the waterline: > 0 on land.</summary>
    static float Shore(float xw, float zw) => xw / S - Layout.BeachShore(zw / S, out _);

    static float Headland(float zw) { Layout.BeachShore(zw / S, out float h); return h; }

    // ================================================================ textures (generated, tileable where they repeat)
    class Tex { public Texture2D sand, ripples, grey, rock, rockN, bark, frond, leaves, grass; }

    static Tex MakeTextures()
    {
        var t = new Tex();
        t.sand = Save("Beach_Sand_Albedo", SandSplat(1536), false, false, true, TextureWrapMode.Clamp);
        t.ripples = Save("Beach_Sand_Ripples_Normal", RippleHeight(512).ToNormal(4f), true, false, false, TextureWrapMode.Repeat);
        t.grey = Save("Beach_Detail_Grey", Flat(8, new Color(0.5f, 0.5f, 0.5f)), false, false, true, TextureWrapMode.Repeat);
        var rockH = RockHeight(512);
        t.rock = Save("Beach_Rock_Albedo", RockAlbedo(rockH), false, false, true, TextureWrapMode.Repeat);
        t.rockN = Save("Beach_Rock_Normal", rockH.ToNormal(6f), true, false, false, TextureWrapMode.Repeat);
        t.bark = Save("Beach_Palm_Bark", Bark(256, 512), false, false, true, TextureWrapMode.Repeat);
        t.frond = Save("Beach_Palm_Frond", Frond(512, 1024), false, true, true, TextureWrapMode.Clamp);
        t.leaves = Save("Beach_Leaves", LeafCluster(512), false, true, true, TextureWrapMode.Clamp);
        t.grass = Save("Beach_Grass", GrassCard(256), false, true, true, TextureWrapMode.Clamp);
        return t;
    }

    /// <summary>The colour of the whole land from above: wet and dry sand, grass and forest floor, rock on steep ground.</summary>
    static Texture2D SandSplat(int n)
    {
        var h = new float[n * n];
        float dx = (X1 - X0) / (n - 1), dz = (Z1 - Z0) / (n - 1);
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++) h[i + n * j] = H((X0 + i * dx) * S, (Z0 + j * dz) * S) / S;
        });
        var px = new Color[n * n];
        Color wet = new Color(.60f, .50f, .33f), dry = new Color(.95f, .87f, .68f), dry2 = new Color(.90f, .80f, .58f);
        Color grass = new Color(.30f, .45f, .16f), grass2 = new Color(.40f, .52f, .20f), forest = new Color(.19f, .28f, .11f);
        Color rock = new Color(.46f, .42f, .37f), rock2 = new Color(.33f, .30f, .27f);
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                int k = i + n * j;
                float x = X0 + i * dx, z = Z0 + j * dz, y = h[k];
                float hx = (h[Mathf.Min(i + 1, n - 1) + n * j] - h[Mathf.Max(i - 1, 0) + n * j]) / (2 * dx);
                float hz = (h[i + n * Mathf.Min(j + 1, n - 1)] - h[i + n * Mathf.Max(j - 1, 0)]) / (2 * dz);
                float slope = Mathf.Sqrt(hx * hx + hz * hz);
                float s = x - Layout.BeachShore(z, out float hm);
                float n1 = Noise.Fbm(x * .08f, 1, z * .08f, 4), n2 = Noise.Fbm(x * .5f, 2, z * .5f, 3), n3 = Noise.Fbm(x * .03f, 3, z * .03f, 3);
                Color c = Color.Lerp(dry, dry2, n2);
                c = Color.Lerp(c, wet, M.SS(0.55f, 0.05f, y));                                   // wet sand along the water
                float veg = M.SS(26, 52, s + 14 * (n3 - .5f)) * (1 - M.SS(0.32f, 0.55f, slope));
                Color green = Color.Lerp(Color.Lerp(grass, grass2, n1), forest, M.SS(0.5f, 0.75f, n3) * M.SS(60, 110, s));
                c = Color.Lerp(c, green, veg);
                float rk = Mathf.Max(M.SS(0.42f, 0.75f, slope), hm * M.SS(0.3f, 0.5f, slope));
                c = Color.Lerp(c, Color.Lerp(rock, rock2, n2), rk);
                c *= 0.92f + 0.16f * n2;
                c.a = 1;
                px[k] = c;
            }
        });
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        t.SetPixels(px); t.Apply();
        return t;
    }

    class HeightMap
    {
        public int w, h; public float[] v;
        public HeightMap(int w, int h) { this.w = w; this.h = h; v = new float[w * h]; }
        public float At(int x, int y) => v[((x % w + w) % w) + w * ((y % h + h) % h)];
        public Texture2D ToNormal(float strength)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (At(x + 1, y) - At(x - 1, y)) * strength, dy = (At(x, y + 1) - At(x, y - 1)) * strength;
                    var n = new Vector3(-dx, -dy, 1).normalized;
                    px[x + w * y] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
            t.SetPixels(px); t.Apply();
            return t;
        }
    }

    /// <summary>Tileable value noise (period in cells).</summary>
    static float TNoise(float u, float v, int period, int seed)
    {
        float x = u * period, y = v * period;
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float H2(int a, int b) { a = ((a % period) + period) % period; b = ((b % period) + period) % period; uint q = (uint)(a * 374761393 + b * 668265263 + seed * 2147483647); q = (q ^ (q >> 13)) * 1274126177u; return (q ^ (q >> 16)) / 4294967295f; }
        return Mathf.Lerp(Mathf.Lerp(H2(ix, iy), H2(ix + 1, iy), fx), Mathf.Lerp(H2(ix, iy + 1), H2(ix + 1, iy + 1), fx), fy);
    }

    static float TFbm(float u, float v, int period, int oct, int seed)
    {
        float s = 0, a = .5f, norm = 0;
        for (int o = 0; o < oct; o++) { s += a * TNoise(u, v, period << o, seed + o * 31); norm += a; a *= .5f; }
        return s / norm;
    }

    static HeightMap RippleHeight(int n)
    {
        var m = new HeightMap(n, n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float warp = TFbm(u, v, 4, 3, 7) * 2.2f;
                float ripple = Mathf.Sin((u * 6 + v * 1 + warp) * Mathf.PI * 2);
                m.v[x + n * y] = ripple * 0.06f + TFbm(u, v, 32, 3, 9) * 0.05f;
            }
        return m;
    }

    static HeightMap RockHeight(int n)
    {
        var m = new HeightMap(n, n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float cracks = 1 - Mathf.Abs(TFbm(u, v, 6, 4, 3) * 2 - 1);
                m.v[x + n * y] = TFbm(u, v, 8, 5, 1) * 0.12f - Mathf.Pow(cracks, 6) * 0.06f;
            }
        return m;
    }

    static Texture2D RockAlbedo(HeightMap hm)
    {
        int n = hm.w; var px = new Color[n * n];
        Color a = new Color(.50f, .46f, .40f), b = new Color(.30f, .28f, .25f), lichen = new Color(.45f, .48f, .30f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                Color c = Color.Lerp(b, a, Mathf.Clamp01(hm.At(x, y) * 7 + .45f));
                c = Color.Lerp(c, lichen, M.SS(.62f, .75f, TFbm(u, v, 5, 3, 21)) * .5f);
                c *= .85f + .3f * TFbm(u, v, 64, 2, 5); c.a = 1;
                px[x + n * y] = c;
            }
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true); t.SetPixels(px); t.Apply(); return t;
    }

    static Texture2D Bark(int w, int h)
    {
        var px = new Color[w * h];
        Color a = new Color(.42f, .33f, .23f), b = new Color(.26f, .20f, .14f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                float ring = Mathf.Pow(Mathf.Abs(Mathf.Sin((v * 9 + TFbm(u, v, 4, 2, 2) * .3f) * Mathf.PI)), 0.4f);
                Color c = Color.Lerp(b, a, ring) * (.85f + .3f * TFbm(u, v, 32, 3, 4)); c.a = 1;
                px[x + w * y] = c;
            }
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true); t.SetPixels(px); t.Apply(); return t;
    }

    /// <summary>A palm frond (u across, v along): a stalk down the middle with narrow leaflets angled toward the tip.</summary>
    static Texture2D Frond(int w, int h)
    {
        var px = new Color[w * h];
        Color dark = new Color(.10f, .28f, .07f), light = new Color(.34f, .55f, .14f), tip = new Color(.55f, .58f, .22f);
        const int Leaflets = 46;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1), v = y / (float)(h - 1);
                float du = Mathf.Abs(u - .5f) * 2;                 // 0 at the stalk, 1 at the edge
                float t = v - du * 0.22f;                           // leaflets slant toward the tip
                float L = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Clamp01(t))), 0.55f) * (t > 0.04f ? 1 : 0);
                float f = t * Leaflets - Mathf.Floor(t * Leaflets);
                float widthHere = 0.42f * (1 - du / Mathf.Max(L, 1e-3f) * 0.7f);
                bool leaflet = du < L && f < widthHere && t < 0.995f;
                bool stalk = du < 0.025f * (1.2f - v);
                float a = (leaflet || stalk) ? 1 : 0;
                Color c = Color.Lerp(dark, light, Mathf.Clamp01(du * .9f + TFbm(u, v, 16, 2, 8) * .3f));
                c = Color.Lerp(c, tip, M.SS(.75f, 1f, du / Mathf.Max(L, 1e-3f)) * .5f);
                if (stalk) c = new Color(.45f, .45f, .20f);
                c.a = a;
                px[x + w * y] = c;
            }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true); tex.SetPixels(px); tex.Apply(); return tex;
    }

    /// <summary>A cluster of broad tropical leaves for bushes.</summary>
    static Texture2D LeafCluster(int n)
    {
        var px = new Color[n * n];
        for (int i = 0; i < px.Length; i++) px[i] = new Color(0, 0, 0, 0);
        var r = new Random(11);
        for (int l = 0; l < 16; l++)
        {
            float ang = (float)(r.NextDouble() * Math.PI * 2), len = .28f + (float)r.NextDouble() * .18f, wid = len * (.32f + (float)r.NextDouble() * .12f);
            Vector2 c0 = new Vector2(.5f, .5f) + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len * .55f;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Color baseC = Color.Lerp(new Color(.12f, .32f, .08f), new Color(.30f, .52f, .14f), (float)r.NextDouble());
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Vector2 p = new Vector2(x / (float)n, y / (float)n) - c0;
                    float a = Vector2.Dot(p, dir) / (len * .5f), b = (p.x * -dir.y + p.y * dir.x) / (wid * .5f);
                    if (a * a + b * b > 1) continue;
                    float vein = Mathf.Abs(b) < .06f ? .75f : 1;
                    Color c = baseC * (.8f + .35f * (1 - Mathf.Abs(b))) * vein; c.a = 1;
                    px[x + n * y] = c;
                }
        }
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true); t.SetPixels(px); t.Apply(); return t;
    }

    static Texture2D GrassCard(int n)
    {
        var px = new Color[n * n];
        for (int i = 0; i < px.Length; i++) px[i] = new Color(0, 0, 0, 0);
        var r = new Random(5);
        for (int b = 0; b < 26; b++)
        {
            float x0 = .1f + (float)r.NextDouble() * .8f, lean = ((float)r.NextDouble() - .5f) * .3f, height = .55f + (float)r.NextDouble() * .42f, width = .025f + (float)r.NextDouble() * .02f;
            Color c = Color.Lerp(new Color(.30f, .45f, .14f), new Color(.55f, .58f, .25f), (float)r.NextDouble() * .6f);
            for (int y = 0; y < n; y++)
            {
                float v = y / (float)n; if (v > height) break;
                float t = v / height, cx = x0 + lean * t * t, hw = width * (1 - t);
                int xa = Mathf.Max(0, Mathf.FloorToInt((cx - hw) * n)), xb = Mathf.Min(n - 1, Mathf.CeilToInt((cx + hw) * n));
                for (int x = xa; x <= xb; x++) { Color cc = c * (.7f + .45f * t); cc.a = 1; px[x + n * y] = cc; }
            }
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true); tex.SetPixels(px); tex.Apply(); return tex;
    }

    static Texture2D Flat(int n, Color c)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n]; for (int i = 0; i < px.Length; i++) px[i] = c;
        t.SetPixels(px); t.Apply(); return t;
    }

    static Texture2D Save(string name, Texture2D t, bool normal, bool alpha, bool srgb, TextureWrapMode wrap)
    {
        string path = TexDir + "/" + name + ".png";
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = srgb && !normal;
        imp.alphaIsTransparency = alpha;
        imp.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        imp.mipmapEnabled = true;
        imp.mipMapsPreserveCoverage = alpha;   // cut-out leaves keep their shape in the distance
        imp.alphaTestReferenceValue = 0.5f;
        imp.wrapMode = wrap;
        imp.anisoLevel = 4;
        imp.maxTextureSize = 2048;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================================================================ materials (URP Lit, GPU instancing on)
    static Dictionary<string, Material> MakeMaterials(Tex t)
    {
        var m = new Dictionary<string, Material>();
        var sand = Lit("Beach_Sand", t.sand, null, 0.18f, false, false, Color.white);
        // fine sand ripples everywhere (detail normal, tiled about every 3 m)
        sand.SetTexture("_DetailAlbedoMap", t.grey);
        sand.SetTexture("_DetailNormalMap", t.ripples);
        sand.SetFloat("_DetailAlbedoMapScale", 1f);
        sand.SetFloat("_DetailNormalMapScale", 0.7f);
        float tile = (X1 - X0) * S / 3f;
        sand.SetTextureScale("_DetailAlbedoMap", new Vector2(tile, tile * (Z1 - Z0) / (X1 - X0)));
        sand.EnableKeyword("_DETAIL_MULX2");
        m["Sand"] = sand;
        m["Rock"] = Lit("Beach_Rock", t.rock, t.rockN, 0.22f, false, false, Color.white, 1f);
        m["Bark"] = Lit("Beach_Palm_Bark", t.bark, null, 0.15f, false, false, Color.white);
        m["Frond"] = Lit("Beach_Palm_Frond", t.frond, null, 0.25f, true, true, Color.white);
        m["Leaves"] = Lit("Beach_Bush_Leaves", t.leaves, null, 0.3f, true, true, Color.white);
        m["Fern"] = Lit("Beach_Fern", t.frond, null, 0.25f, true, true, new Color(.75f, .95f, .7f));
        m["Grass"] = Lit("Beach_Grass", t.grass, null, 0.1f, true, true, Color.white);
        foreach (var mat in m.Values) EditorUtility.SetDirty(mat);
        return m;
    }

    static Material Lit(string name, Texture2D albedo, Texture2D normal, float smooth, bool cutout, bool twoSided, Color tint, float normalScale = 1f)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) throw new Exception("The URP Lit shader was not found (Universal Render Pipeline/Lit).");
        string path = MatDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = sh;
        mat.SetTexture("_BaseMap", albedo); mat.SetTexture("_MainTex", albedo);
        mat.SetColor("_BaseColor", tint); mat.SetColor("_Color", tint);
        mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", 0f);
        if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.SetFloat("_BumpScale", normalScale); mat.EnableKeyword("_NORMALMAP"); }
        else mat.DisableKeyword("_NORMALMAP");
        if (cutout)
        {
            mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
        }
        if (twoSided) { mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true; }
        mat.enableInstancing = true;
        return mat;
    }

    // ================================================================ terrain: mesh tiles from the shared height function
    static void BuildTerrain(GameObject parent, Material sand)
    {
        const float step = 0.75f;          // design units between vertices (3 m at World Scale 4)
        const int quads = 64;              // per tile side
        float tileSize = step * quads;
        int tiles = 0;
        for (float tz = Z0; tz < Z1; tz += tileSize)
            for (float tx = X0; tx < X1; tx += tileSize)
            {
                Mesh mesh = TerrainTile(tx, tz, step, quads);
                if (mesh == null) continue;
                string name = $"Beach_Terrain_{tiles:00}";
                SaveMesh(mesh, name);
                var go = Child(parent, name);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = sand;
                mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                tiles++;
            }
        Debug.Log($"[Tropical beach] {tiles} terrain tiles.");
    }

    struct V { public Vector3 p, n; public Vector2 uv; }

    /// <summary>One tile of the land: a height grid, with every triangle cut off at the water line (WaterCut).</summary>
    static Mesh TerrainTile(float tx, float tz, float step, int quads)
    {
        int n = quads + 1;
        var grid = new V[n * n];
        bool any = false;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float xd = tx + i * step, zd = tz + j * step, xw = xd * S, zw = zd * S;
                float y = H(xw, zw);
                if (y > WaterCut) any = true;
                grid[i + n * j] = new V { p = new Vector3(xw, y, zw), n = Normal(xw, zw), uv = new Vector2((xd - X0) / (X1 - X0), (zd - Z0) / (Z1 - Z0)) };
            }
        if (!any) return null;

        var verts = new List<V>(); var tris = new List<int>();
        var gridIndex = new int[n * n]; for (int k = 0; k < gridIndex.Length; k++) gridIndex[k] = -1;
        int Grid(int k) { if (gridIndex[k] < 0) { gridIndex[k] = verts.Count; verts.Add(grid[k]); } return gridIndex[k]; }
        int Add(V v) { verts.Add(v); return verts.Count - 1; }
        V Lerp(V a, V b, float t) => new V { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t).normalized, uv = Vector2.Lerp(a.uv, b.uv, t) };

        void Tri(int a, int b, int c)
        {
            V va = grid[a], vb = grid[b], vc = grid[c];
            bool ia = va.p.y >= WaterCut, ib = vb.p.y >= WaterCut, ic = vc.p.y >= WaterCut;
            if (ia && ib && ic) { tris.Add(Grid(a)); tris.Add(Grid(b)); tris.Add(Grid(c)); return; }
            if (!ia && !ib && !ic) return;
            // clip the triangle against the water plane (keep the part above it)
            var poly = new List<int>(4);
            int[] ids = { a, b, c };
            for (int e = 0; e < 3; e++)
            {
                int k0 = ids[e], k1 = ids[(e + 1) % 3];
                V p0 = grid[k0], p1 = grid[k1];
                bool in0 = p0.p.y >= WaterCut, in1 = p1.p.y >= WaterCut;
                if (in0) poly.Add(Grid(k0));
                if (in0 != in1) poly.Add(Add(Lerp(p0, p1, (WaterCut - p0.p.y) / (p1.p.y - p0.p.y))));
            }
            for (int q = 1; q + 1 < poly.Count; q++) { tris.Add(poly[0]); tris.Add(poly[q]); tris.Add(poly[q + 1]); }
        }

        for (int j = 0; j < quads; j++)
            for (int i = 0; i < quads; i++)
            {
                int k00 = i + n * j, k10 = k00 + 1, k01 = k00 + n, k11 = k01 + 1;
                Tri(k00, k01, k11); Tri(k00, k11, k10);
            }
        if (tris.Count == 0) return null;

        var mesh = new Mesh { name = "Beach terrain" };
        if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        var P = new Vector3[verts.Count]; var N = new Vector3[verts.Count]; var UV = new Vector2[verts.Count];
        for (int k = 0; k < verts.Count; k++) { P[k] = verts[k].p; N[k] = verts[k].n; UV[k] = verts[k].uv; }
        mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    // ================================================================ palm trees
    static void BuildPalms(GameObject parent, Material bark, Material frond)
    {
        const int Variants = 4;
        var lod0 = new Mesh[Variants]; var lod1 = new Mesh[Variants]; var heights = new float[Variants];
        for (int v = 0; v < Variants; v++)
        {
            heights[v] = 8 + v * 1.6f;
            lod0[v] = SaveMesh(PalmMesh(100 + v, heights[v], true), $"Beach_Palm_{v}_LOD0");
            lod1[v] = SaveMesh(PalmMesh(100 + v, heights[v], false), $"Beach_Palm_{v}_LOD1");
        }
        var placed = new List<Vector2>();
        int made = 0;
        for (int tries = 0; tries < 20000 && made < 190; tries++)
        {
            float zd = Rf(-185, 195), shore = Layout.BeachShore(zd, out float hm);
            if (hm > 0.6f) continue;                                // not on the rocky points
            float sd = Rf(7, 46) * (Rf(0, 1) < 0.25f ? 1.6f : 1);   // mostly a band just behind the sand
            float xw = (shore + sd) * S, zw = zd * S;
            float y = H(xw, zw);
            if (y < 0.4f * S || Normal(xw, zw).y < 0.9f) continue;
            if (TooClose(placed, xw, zw, 5.5f)) continue;
            // palms grow in loose groups: a second one near the last is likely
            placed.Add(new Vector2(xw, zw));
            int v = (int)Rf(0, Variants - 0.001f);
            var go = new GameObject($"Palm_{made:000}");
            go.transform.SetParent(parent.transform, false);
            go.transform.position = new Vector3(xw, y - 0.15f, zw);
            // lean toward the sea (-x), with some spread
            float yaw = 180 + Rf(-55, 55);
            go.transform.rotation = Quaternion.Euler(0, yaw + 90, 0);   // the mesh leans along +x
            float sc = Rf(0.85f, 1.2f);
            go.transform.localScale = Vector3.one * sc;
            AddLods(go, new[] { lod0[v], lod1[v] }, new[] { new[] { bark, frond }, new[] { bark, frond } }, new[] { 0.12f, 0.018f });
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = 0.35f; cap.height = heights[v]; cap.center = new Vector3(heights[v] * 0.12f, heights[v] * 0.5f, 0); cap.direction = 1;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            made++;
        }
        Debug.Log($"[Tropical beach] {made} palm trees.");
    }

    /// <summary>A palm: a curved, ringed trunk (submesh 0) and a crown of drooping fronds (submesh 1). Leans along +x.</summary>
    static Mesh PalmMesh(int seed, float height, bool detailed)
    {
        var r = new Random(seed);
        float R() => (float)r.NextDouble();
        int sides = detailed ? 10 : 6, segs = detailed ? 14 : 6;
        float lean = height * (0.16f + 0.18f * R());
        Vector3 Path(float t) => new Vector3(lean * Mathf.Pow(t, 1.7f), height * t, 0);
        float Radius(float t) => 0.26f * (1 - 0.42f * t) + 0.12f * Mathf.Exp(-t * 14);

        var P = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>();
        var trunk = new List<int>(); var fronds = new List<int>();
        for (int s = 0; s <= segs; s++)
        {
            float t = s / (float)segs;
            Vector3 c = Path(t), tan = (Path(Mathf.Min(1, t + 0.01f)) - Path(Mathf.Max(0, t - 0.01f))).normalized;
            Vector3 side = Vector3.Cross(tan, Vector3.forward).normalized, side2 = Vector3.Cross(side, tan);
            for (int k = 0; k <= sides; k++)
            {
                float a = k / (float)sides * Mathf.PI * 2;
                Vector3 n = side * Mathf.Cos(a) + side2 * Mathf.Sin(a);
                P.Add(c + n * Radius(t)); N.Add(n); UV.Add(new Vector2(k / (float)sides, t * height / 1.4f));
            }
        }
        for (int s = 0; s < segs; s++)
            for (int k = 0; k < sides; k++)
            {
                int a = s * (sides + 1) + k, b = a + sides + 1;
                trunk.Add(a); trunk.Add(b); trunk.Add(a + 1); trunk.Add(a + 1); trunk.Add(b); trunk.Add(b + 1);
            }

        // crown
        Vector3 top = Path(1);
        int count = detailed ? 12 : 7, fsegs = detailed ? 9 : 4;
        for (int f = 0; f < count; f++)
        {
            float yaw = f / (float)count * Mathf.PI * 2 + R() * 0.4f;
            bool young = f % 4 == 0;                                     // a few fronds still point up
            float len = (young ? 3.2f : 4.6f) + R() * 1.4f, wid = 0.9f + R() * 0.3f;
            float elev = (young ? 60 : 32 + R() * 18) * Mathf.Deg2Rad, droop = (young ? 40 : 110 + R() * 30) * Mathf.Deg2Rad;
            Vector3 dirH = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
            Vector3 across = Vector3.Cross(Vector3.up, dirH).normalized;
            Vector3 p = top; int baseIdx = P.Count;
            for (int s = 0; s <= fsegs; s++)
            {
                float t = s / (float)fsegs;
                float e = elev - droop * t * t;
                Vector3 dir = dirH * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
                if (s > 0) p += dir * (len / fsegs);
                float w = wid * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp(t, 0.05f, 1f)), 0.6f) * 0.5f + 0.05f;
                Vector3 up = Vector3.Cross(across, dir).normalized;
                Vector3 fold = up * w * 0.25f;                            // the leaflets fold up a little (V shape)
                P.Add(p - across * w + fold); N.Add(up); UV.Add(new Vector2(0, t));
                P.Add(p + up * 0.02f); N.Add(up); UV.Add(new Vector2(0.5f, t));
                P.Add(p + across * w + fold); N.Add(up); UV.Add(new Vector2(1, t));
            }
            for (int s = 0; s < fsegs; s++)
                for (int c = 0; c < 2; c++)
                {
                    int a = baseIdx + s * 3 + c, b = a + 3;
                    fronds.Add(a); fronds.Add(b); fronds.Add(a + 1); fronds.Add(a + 1); fronds.Add(b); fronds.Add(b + 1);
                }
        }

        var mesh = new Mesh { name = "Palm" };
        mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, UV);
        mesh.subMeshCount = 2; mesh.SetTriangles(trunk, 0); mesh.SetTriangles(fronds, 1);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    // ================================================================ vegetation
    static void BuildVegetation(GameObject parent, Material leaves, Material fern, Material grass)
    {
        var bush0 = new Mesh[3]; var bush1 = new Mesh[3]; var fern0 = new Mesh[2]; var fern1 = new Mesh[2];
        for (int v = 0; v < 3; v++) { bush0[v] = SaveMesh(BushMesh(200 + v, true), $"Beach_Bush_{v}_LOD0"); bush1[v] = SaveMesh(BushMesh(200 + v, false), $"Beach_Bush_{v}_LOD1"); }
        for (int v = 0; v < 2; v++) { fern0[v] = SaveMesh(FernMesh(300 + v, true), $"Beach_Fern_{v}_LOD0"); fern1[v] = SaveMesh(FernMesh(300 + v, false), $"Beach_Fern_{v}_LOD1"); }

        var bushes = Child(parent, "Bushes"); var ferns = Child(parent, "Ferns"); var grassRoot = Child(parent, "Grass");
        var placed = new List<Vector2>();
        int nb = 0, nf = 0;
        for (int tries = 0; tries < 60000 && (nb < 520 || nf < 340); tries++)
        {
            float xd = Rf(X0 + 10, X1 - 30), zd = Rf(Z0 + 30, Z1 - 30);
            float xw = xd * S, zw = zd * S, y = H(xw, zw);
            float s = Shore(xw, zw);
            if (y < 0.8f * S || s < 22 + 14 * Noise.Fbm(xd * .03f, 3, zd * .03f, 3)) continue;   // vegetation starts behind the sand
            if (Normal(xw, zw).y < 0.82f) continue;
            if (TooClose(placed, xw, zw, 3.2f)) continue;
            bool isFern = Rf(0, 1) < 0.4f;
            if (isFern ? nf >= 340 : nb >= 520) continue;
            placed.Add(new Vector2(xw, zw));
            var go = new GameObject(isFern ? $"Fern_{nf:000}" : $"Bush_{nb:000}");
            go.transform.SetParent((isFern ? ferns : bushes).transform, false);
            go.transform.SetPositionAndRotation(new Vector3(xw, y - 0.1f, zw), Quaternion.Euler(0, Rf(0, 360), 0));
            go.transform.localScale = Vector3.one * Rf(0.8f, 1.5f);
            if (isFern) { int v = (int)Rf(0, 1.999f); AddLods(go, new[] { fern0[v], fern1[v] }, new[] { new[] { fern }, new[] { fern } }, new[] { 0.06f, 0.012f }); nf++; }
            else { int v = (int)Rf(0, 2.999f); AddLods(go, new[] { bush0[v], bush1[v] }, new[] { new[] { leaves }, new[] { leaves } }, new[] { 0.08f, 0.015f }); nb++; }
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // grass: tufts combined into one mesh per area (thousands of tufts, few draw calls), culled in the distance
        float cell = 40;   // design units
        int g = 0;
        for (float zd = Z0; zd < Z1; zd += cell)
            for (float xd = X0; xd < X1; xd += cell)
            {
                var mesh = GrassPatch(xd, zd, cell);
                if (mesh == null) continue;
                SaveMesh(mesh, $"Beach_Grass_{g:00}");
                var go = Child(grassRoot, $"Grass_{g:00}");
                AddLods(go, new[] { mesh }, new[] { new[] { grass } }, new[] { 0.05f });
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                g++;
            }
        Debug.Log($"[Tropical beach] {nb} bushes, {nf} ferns, {g} grass patches.");
    }

    static Mesh BushMesh(int seed, bool detailed)
    {
        var r = new Random(seed); float R() => (float)r.NextDouble();
        var P = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
        int cards = detailed ? 18 : 8; float rad = 0.9f + R() * 0.5f;
        for (int c = 0; c < cards; c++)
        {
            float yaw = R() * Mathf.PI * 2, elev = Mathf.Lerp(0.05f, 1.2f, R());
            Vector3 dir = new Vector3(Mathf.Cos(yaw) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Sin(yaw) * Mathf.Cos(elev));
            Vector3 centre = dir * rad * (0.4f + 0.5f * R()) + Vector3.up * rad * 0.55f;
            float size = 0.9f + R() * 0.7f;
            Vector3 right = Vector3.Cross(Vector3.up, dir); if (right.sqrMagnitude < 0.01f) right = Vector3.right; right.Normalize();
            Vector3 up = Vector3.Cross(dir, right).normalized;
            int b = P.Count;
            Vector3[] q = { -right - up, right - up, right + up, -right + up };
            Vector2[] uv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            for (int k = 0; k < 4; k++) { P.Add(centre + q[k] * size * 0.5f); N.Add((dir + Vector3.up * 0.6f).normalized); UV.Add(uv[k]); }
            T.Add(b); T.Add(b + 2); T.Add(b + 1); T.Add(b); T.Add(b + 3); T.Add(b + 2);
        }
        var mesh = new Mesh { name = "Bush" };
        mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    static Mesh FernMesh(int seed, bool detailed)
    {
        var r = new Random(seed); float R() => (float)r.NextDouble();
        var P = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
        int count = detailed ? 9 : 5, segs = detailed ? 5 : 3;
        for (int f = 0; f < count; f++)
        {
            float yaw = f / (float)count * Mathf.PI * 2 + R() * 0.5f, len = 1.1f + R() * 0.7f, wid = 0.45f;
            float elev = (45 + R() * 20) * Mathf.Deg2Rad, droop = (70 + R() * 30) * Mathf.Deg2Rad;
            Vector3 dirH = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)), across = Vector3.Cross(Vector3.up, dirH).normalized;
            Vector3 p = Vector3.zero; int b = P.Count;
            for (int s = 0; s <= segs; s++)
            {
                float t = s / (float)segs, e = elev - droop * t;
                Vector3 dir = dirH * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
                if (s > 0) p += dir * (len / segs);
                float w = wid * Mathf.Sin(Mathf.PI * Mathf.Clamp(t, 0.08f, 1f)) * 0.5f + 0.03f;
                Vector3 up = Vector3.Cross(across, dir).normalized;
                P.Add(p - across * w); N.Add(up); UV.Add(new Vector2(0, t));
                P.Add(p + across * w); N.Add(up); UV.Add(new Vector2(1, t));
            }
            for (int s = 0; s < segs; s++) { int a = b + s * 2; T.Add(a); T.Add(a + 2); T.Add(a + 1); T.Add(a + 1); T.Add(a + 2); T.Add(a + 3); }
        }
        var mesh = new Mesh { name = "Fern" };
        mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    /// <summary>Grass tufts (3 crossed cards each) over one area, as a single mesh. Null if no grass grows there.</summary>
    static Mesh GrassPatch(float xd0, float zd0, float cell)
    {
        var P = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
        int tufts = 0;
        for (int i = 0; i < 1400; i++)
        {
            float xd = xd0 + Rf(0, cell), zd = zd0 + Rf(0, cell), xw = xd * S, zw = zd * S, y = H(xw, zw);
            float s = Shore(xw, zw);
            if (y < 0.7f * S || s < 12) continue;
            float dens = M.SS(12, 40, s) * M.SS(0.4f, 0.6f, Noise.Fbm(xd * .07f, 5, zd * .07f, 3) + 0.15f);
            if (Rf(0, 1) > dens) continue;
            if (Normal(xw, zw).y < 0.8f) continue;
            float hgt = Rf(0.5f, 1.0f), wid = Rf(0.6f, 1.0f), yaw0 = Rf(0, Mathf.PI);
            for (int c = 0; c < 3; c++)
            {
                float yaw = yaw0 + c * Mathf.PI / 3;
                Vector3 d = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * wid * 0.5f, b0 = new Vector3(xw, y - 0.05f, zw);
                int b = P.Count;
                P.Add(b0 - d); P.Add(b0 + d); P.Add(b0 + d + Vector3.up * hgt); P.Add(b0 - d + Vector3.up * hgt);
                for (int k = 0; k < 4; k++) N.Add(Vector3.up);
                UV.Add(new Vector2(0, 0)); UV.Add(new Vector2(1, 0)); UV.Add(new Vector2(1, 1)); UV.Add(new Vector2(0, 1));
                T.Add(b); T.Add(b + 2); T.Add(b + 1); T.Add(b); T.Add(b + 3); T.Add(b + 2);
            }
            tufts++;
        }
        if (tufts == 0) return null;
        var mesh = new Mesh { name = "Grass" };
        if (P.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    // ================================================================ rocks
    static void BuildRocks(GameObject parent, Material rock)
    {
        const int Variants = 6;
        var lod0 = new Mesh[Variants]; var lod1 = new Mesh[Variants];
        for (int v = 0; v < Variants; v++) { lod0[v] = SaveMesh(RockMesh(400 + v, 3), $"Beach_Rock_{v}_LOD0"); lod1[v] = SaveMesh(RockMesh(400 + v, 1), $"Beach_Rock_{v}_LOD1"); }

        var points = Child(parent, "Headland_Rocks"); var shoreRocks = Child(parent, "Shoreline_Rocks");
        var scattered = Child(parent, "Scattered_Rocks"); var shallow = Child(parent, "Shallow_Water_Rocks"); var inland = Child(parent, "Inland_Outcrops");
        int total = 0;
        // rocky points at both ends of the bay: big rocks in the surf and along the cliffs
        total += Scatter(points, lod0, lod1, rock, 140, 6f, (out Vector3 p, out float size) =>
        {
            float zd = Rf(0, 1) < 0.5f ? Rf(-200, -130) : Rf(130, 215);
            float shore = Layout.BeachShore(zd, out float hm);
            size = Rf(2.5f, 9f);
            p = default;
            if (hm < 0.3f) return false;
            float sd = Rf(-14, 26);
            float xw = (shore + sd) * S, zw = zd * S;
            p = new Vector3(xw, H(xw, zw) - size * 0.3f, zw);
            return true;
        });
        // boulder groups on the beach and in the surf (some half in the water)
        total += Scatter(shoreRocks, lod0, lod1, rock, 70, 5f, (out Vector3 p, out float size) =>
        {
            float zd = Rf(-170, 180), sd = Rf(-10, 6);
            float xw = (Layout.BeachShore(zd, out _) + sd) * S, zw = zd * S;
            size = Rf(1.5f, 5f);
            p = new Vector3(xw, H(xw, zw) - size * 0.35f, zw);
            return Noise.Fbm(zd * .05f, 4, 1, 2) > 0.5f;   // in groups, not evenly spread
        });
        // small rocks and pebbles on the sand
        total += Scatter(scattered, lod0, lod1, rock, 320, 2f, (out Vector3 p, out float size) =>
        {
            float zd = Rf(-185, 195), sd = Rf(-2, 40);
            float xw = (Layout.BeachShore(zd, out _) + sd) * S, zw = zd * S;
            size = Rf(0.25f, 1.3f);
            p = new Vector3(xw, H(xw, zw) - size * 0.25f, zw);
            return H(xw, zw) > -0.5f;
        });
        // rocks in the shallows (they continue the reef and break up the sandy slope)
        total += Scatter(shallow, lod0, lod1, rock, 90, 6f, (out Vector3 p, out float size) =>
        {
            float zd = Rf(-180, 190), sd = -Rf(8, 70);
            float xw = (Layout.BeachShore(zd, out _) + sd) * S, zw = zd * S;
            size = Rf(1.5f, 6f);
            float y = H(xw, zw);
            p = new Vector3(xw, y - size * 0.3f, zw);
            return y < -1f && Noise.Fbm(xw * .01f, 8, zw * .01f, 2) > 0.45f;
        });
        // outcrops on the hills
        total += Scatter(inland, lod0, lod1, rock, 50, 8f, (out Vector3 p, out float size) =>
        {
            float xd = Rf(560, 700), zd = Rf(-200, 210), xw = xd * S, zw = zd * S;
            size = Rf(3f, 9f);
            p = new Vector3(xw, H(xw, zw) - size * 0.4f, zw);
            return Shore(xw, zw) > 50 && H(xw, zw) > 2 * S;
        });
        Debug.Log($"[Tropical beach] {total} rocks.");
    }

    delegate bool Spot(out Vector3 p, out float size);

    static int Scatter(GameObject parent, Mesh[] lod0, Mesh[] lod1, Material mat, int count, float spacing, Spot spot)
    {
        var placed = new List<Vector2>(); int made = 0;
        for (int tries = 0; tries < count * 40 && made < count; tries++)
        {
            if (!spot(out Vector3 p, out float size)) continue;
            if (TooClose(placed, p.x, p.z, spacing + size * 0.6f)) continue;
            placed.Add(new Vector2(p.x, p.z));
            int v = (int)Rf(0, lod0.Length - 0.001f);
            var go = new GameObject($"Rock_{made:000}");
            go.transform.SetParent(parent.transform, false);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(Rf(-12, 12), Rf(0, 360), Rf(-12, 12)));
            go.transform.localScale = new Vector3(size * Rf(0.8f, 1.25f), size * Rf(0.55f, 0.9f), size * Rf(0.8f, 1.25f));
            AddLods(go, new[] { lod0[v], lod1[v] }, new[] { new[] { mat }, new[] { mat } }, new[] { 0.07f, 0.008f });
            if (size > 1.2f) go.AddComponent<MeshCollider>().sharedMesh = lod1[v];   // small pebbles need no collider
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
            made++;
        }
        return made;
    }

    /// <summary>A rough rock: a subdivided icosahedron pushed in and out by noise, flattened a little.</summary>
    static Mesh RockMesh(int seed, int subdiv)
    {
        var verts = new List<Vector3>(); var tris = new List<int>();
        float t = (1 + Mathf.Sqrt(5)) / 2;
        Vector3[] ico = { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
        int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
        foreach (var v in ico) verts.Add(v.normalized);
        tris.AddRange(f);
        for (int s = 0; s < subdiv; s++)
        {
            var mid = new Dictionary<long, int>(); var nt = new List<int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(key, out int i)) return i;
                verts.Add(((verts[a] + verts[b]) * 0.5f).normalized); mid[key] = verts.Count - 1; return verts.Count - 1;
            }
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            tris = nt;
        }
        float o = seed * 7.13f;
        var uv = new Vector2[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 d = verts[i];
            float r = 1 + 0.38f * (Noise.Fbm(d.x * 1.6f + o, d.y * 1.6f, d.z * 1.6f, 3) - .5f) + 0.12f * (Noise.Fbm(d.x * 5 + o, d.y * 5, d.z * 5, 2) - .5f);
            Vector3 p = d * r * 0.5f; p.y *= 0.8f; if (p.y < -0.25f) p.y = Mathf.Lerp(p.y, -0.25f, 0.6f);   // flatter underside
            verts[i] = p;
            uv[i] = Mathf.Abs(d.y) > 0.6f ? new Vector2(p.x, p.z) : (Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
        }
        var mesh = new Mesh { name = "Rock" };
        mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    // ================================================================ reef fish (OceanViz species that stay in the bay)
    struct FishKind { public string name; public int schools, size; public bool bottom; public FishKind(string n, int s, int z, bool b) { name = n; schools = s; size = z; bottom = b; } }

    static int BuildFish(GameObject parent)
    {
        FishKind[] kinds =
        {
            new FishKind("Damselfish", 4, 18, true), new FishKind("Mediterranean Parrotfish", 3, 9, true), new FishKind("Red Mullet", 2, 10, true),
            new FishKind("Common Dentex", 2, 8, true), new FishKind("Grouper", 3, 1, true), new FishKind("Sea Bass", 2, 12, false),
            new FishKind("European Pilchard", 2, 28, false), new FishKind("Loggerhead Sea Turtle", 3, 1, false), new FishKind("Green Crab", 6, 1, true),
        };
        Vector3 home = new Vector3(530 * S, 0, Layout.BeachZC * S);
        int total = 0;
        foreach (var k in kinds)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/OceanVizFish/Prefabs/{k.name}.prefab");
            if (prefab == null) { Debug.LogWarning($"[Tropical beach] No OceanViz prefab for {k.name} (run Tools > OceanViz Fish > Add All Fish once); skipped."); continue; }
            var probe = prefab.GetComponent<OceanVizFish>();
            bool crawler = probe != null && probe.onSeabed;
            var box = prefab.GetComponent<BoxCollider>();
            float half = box != null ? Mathf.Max(box.size.x, box.size.y, box.size.z) * prefab.transform.localScale.x * 0.5f : 0.3f;
            for (int g = 0; g < k.schools; g++)
            {
                if (!FindFishSpot(k.bottom, crawler, half, out Vector3 centre)) continue;
                var group = new GameObject(k.size > 1 ? $"{k.name} school {g + 1}" : $"{k.name} {g + 1}");
                group.transform.SetParent(parent.transform, false);
                group.transform.position = centre;
                var school = group.AddComponent<OceanVizSchool>();
                school.minRealDepth = 0; school.maxRealDepth = 60;     // the bay's shallows
                school.nearBottom = k.bottom;
                school.heightAboveBottom = crawler ? Vector2.zero : new Vector2(0.5f + half, 3f + half * 2);
                school.spacing = Mathf.Clamp(half * 2.5f, 0.3f, 4f);
                school.legLength = new Vector2(10, 40);
                school.stayInHomeArea = true; school.homeCentre = home; school.homeSpace = parent.transform.parent; school.homeRadius = 160 * S;
                float yaw = Rf(0, 360);
                for (int n = 0; n < k.size; n++)
                {
                    Vector3 p = centre + (n == 0 ? Vector3.zero : new Vector3(Rf(-3, 3), Rf(-1, 1), Rf(-3, 3)) * Mathf.Max(1, half * 2));
                    if (n > 0 && !crawler && !OceanVizWorld.IsOpenWater(p, half + 0.3f)) p = centre;
                    var fish = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
                    fish.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw + Rf(-15, 15), 0));
                    float scale = prefab.transform.localScale.x * Rf(0.85f, 1.15f);
                    fish.transform.localScale = Vector3.one * scale;
                    var ovf = fish.GetComponent<OceanVizFish>(); if (ovf != null) ovf.placedScale = scale;
                    total++;
                }
            }
        }
        return total;
    }

    /// <summary>A spot in the bay's shallows (2-15 m of water at World Scale 1, scaled), on or near the sand for bottom fish.</summary>
    static bool FindFishSpot(bool bottom, bool crawler, float half, out Vector3 p)
    {
        for (int i = 0; i < 400; i++)
        {
            float zd = Rf(-160, 170), sd = -Rf(12, 95);
            float xw = (Layout.BeachShore(zd, out float hm) + sd) * S, zw = zd * S;
            if (hm > 0.5f) continue;
            float floor = Layout.BeachHeight(xw / S, zw / S) * S;
            if (floor > -2.5f * S || floor < -16 * S) continue;
            float y = crawler ? floor + half + 0.2f : bottom ? floor + Rf(0.8f, 2.5f) + half : Mathf.Lerp(floor, -1.5f * S, Rf(0.3f, 0.7f));
            p = new Vector3(xw, y, zw);
            if (crawler || OceanVizWorld.IsOpenWater(p, half + 1f)) return true;
        }
        p = Vector3.zero;
        return false;
    }

    // ================================================================ helpers
    static float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static bool TooClose(List<Vector2> pts, float x, float z, float d)
    {
        float d2 = d * d;
        foreach (var q in pts) if ((q.x - x) * (q.x - x) + (q.y - z) * (q.y - z) < d2) return true;
        return false;
    }

    /// <summary>Puts each LOD mesh on its own child and sets up the LOD Group (screen heights per LOD, the last one culls).</summary>
    static void AddLods(GameObject go, Mesh[] meshes, Material[][] mats, float[] screenHeights)
    {
        var lods = new LOD[meshes.Length];
        for (int i = 0; i < meshes.Length; i++)
        {
            var child = new GameObject("LOD" + i);
            child.transform.SetParent(go.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = meshes[i];
            var mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats[i];
            mr.shadowCastingMode = i == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            lods[i] = new LOD(screenHeights[i], new Renderer[] { mr });
        }
        var group = go.AddComponent<LODGroup>();
        group.SetLODs(lods);
        group.RecalculateBounds();
    }

    static Mesh SaveMesh(Mesh mesh, string name)
    {
        string path = MeshDir + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
        mesh.name = name;
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static void CreateFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        CreateFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
