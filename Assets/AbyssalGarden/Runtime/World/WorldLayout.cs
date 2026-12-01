// World layout: the original Abyssal Garden plus the Blue Hole that descends through the deep ocean zones.
using System;
using UnityEngine;

namespace AbyssalGarden
{
    public static class Layout
    {
        // ---------------------------------------------------------------- world scale
        // Everything below is in DESIGN space (the original sizes). The whole world is drawn, collided with and
        // measured at Scale times that size: world position = design position * Scale.
        // Set it in Assets/AbyssalGarden/Resources/AbyssalWorldSettings.asset ("World Scale").
        static float scale = -1;

        /// <summary>How many times bigger than the original the world is (1 = original). Main thread only on first use.</summary>
        public static float Scale
        {
            get
            {
                if (scale <= 0)
                {
                    var settings = Resources.Load<AbyssalWorldSettings>("AbyssalWorldSettings");
                    scale = settings != null ? Mathf.Clamp(settings.worldScale, 0.1f, 10f) : 1f;
                    CaptureBeach(scale);
                }
                return scale;
            }
        }

        /// <summary>Reads the World Scale setting again (after it was changed), and where the beach is.</summary>
        public static void RefreshScale() { scale = -1; }

        public static Vector3 ToWorld(Vector3 design) => design * Scale;
        public static Vector3 ToDesign(Vector3 world) => world / Scale;

        // ---------------------------------------------------------------- the original garden (world.js)
        // designed rock masses: ax, az, bx, bz, radius, top, overhang, waist
        public static readonly float[] Mesas =
        {
            -37, -42, -33, -22, 9, -7, 3.5f, 2,   -29, -15, -33, 5, 12, -14, 3, 2,   -36, 11, -30, 27, 9, -5, 4, 2,  // west wall of the main canyon
            30, -45, 35, -27, 9, -9, 4, 2,   37, -20, 31, -3, 11, -16, 3, 2,   32, 5, 35, 9, 7, -8, 4, 2,           // east wall
            19, -15, 19, -15, 4.4f, -6, 2, 1.5f,   // pillar with window
            6, -88, 6, -88, 10, -34, 0, 0,         // mound in the kelp basin
            0, -106, 0, -106, 8, 3, 2, 2,          // pillar reaching the surface
            44, 6, 47, -8, 7, -17, 3, 1,           // ship supports
            33, 29, 37, 12, 9, -19, -6.5f, 0,      // sloped sunlit wall beside the wreck
            74, 14, 74, 14, 8, -15, 3, 1,
            -84, -34, -80, -12, 10, -7, 6, 2,   -78, -6, -83, 12, 12, -13, 5, 2,   -82, 18, -79, 32, 9, -8, 6, 2,   // sponge canyon west wall
            -17, 62, -19, 78, 10, -6, 9, 3,   -21, 84, -18, 100, 11, -9, 8, 3,     // grotto overhang cliff
            22, 67, 24, 80, 7, -11, 6, 2,          // grotto coral rock
            -16, 122, 34, 122, 9, -27, 3, 2,       // grotto far wall
        };
        // vertical ring arches: cx, cy, cz, yaw, major radius, minor radius, y squash
        public static readonly float[] Arches =
        {
            -23, -9.5f, -16, 0.3f, 4.2f, 1.4f, 1.2f,
            0, -45, -34, 1.57f, 14, 2.7f, 1.2f,
            -40, -45, 44, 1.57f, 10, 2.2f, 1.3f,
        };
        // carved tunnels: ax, ay, az, radius, bx, by, bz
        public static readonly float[] Holes =
        {
            19, -21, -23, 2.5f, 19, -21, -7,
            9, -37, 108, 4.2f, 9, -34, 136,
        };
        // regions kept free of random mesas: ax, az, bx, bz, radius, softness (last one: the passage to the Blue Hole)
        public static readonly float[] Clears =
        {
            0, -45, 0, 35, 22, 10,   0, -86, 0, -86, 46, 12,   42, 24, 74, 6, 22, 10,   72, -26, 72, -26, 26, 10,
            -60, -36, -60, 36, 13, 8,   -60, 42, -18, 46, 12, 8,   4, 58, 8, 100, 24, 10,   -34, -74, -56, -46, 11, 8,
            120, 0, 214, 0, 30, 12,
        };
        public static readonly Vector2 Purple = new Vector2(6, 84);
        public static readonly float[] Magenta =
        {
            14, 6, 13,  -4, 20, 9,  6, 84, 30,  -58, 8, 10,  50, 30, 12,  8, -70, 10,  -12, -98, 9,  -36, 44, 9,
            -46, -60, 9,  24, 42, 8,  -56, 26, 9,  -44, 38, 8,  -10, 44, 8,  12, 24, 8,  -50, -45, 8,
        };

        // preset viewpoints (position with y relative to the sea floor, look-at point), keys 1-6
        public static readonly float[][] Poses =
        {
            new float[] { 10, 1.3f, 7, -9, -31, -10 },
            new float[] { 50, 1.3f, 34, 58, -23, 8 },
            new float[] { -26, 2.2f, -100, 0, -9, -108 },
            new float[] { -55, 1.5f, -18, -60, -30, 8 },
            new float[] { 10, 1.2f, -62, 6, -22, -90 },
            new float[] { 3, 1.6f, 62, 1, -28, 100 },
        };
        // the original 60 s camera path (position + look-at); the generator keeps it clear of plants and rocks
        public static readonly float[] Fly =
        {
            10, -42.2f, 7, -9, -31, -10,   7.5f, -41.8f, 5.5f, -10, -31, -12,   9, -40.5f, 18, 17, -37, 42,   22, -39.2f, 40, 48, -36, 45,
            38, -39.2f, 46, 57, -27, 18,   50, -40.4f, 35, 58, -24, 8,   55, -39, 20, 60, -18, -10,   58, -34, -12, 40, -26, -60,
            50, -30, -44, 10, -26, -80,   30, -30, -70, 4, -28, -90,   12, -38.5f, -62, 6, -27, -90,   -4, -36.5f, -70, 0, -14, -100,
            -16, -37, -84, 0, -22, -108,   -29, -38, -90, -44, -34, -60,   -41, -38, -70, -56, -34, -40,   -53, -38, -50, -60, -34, -20,
            -58, -38, -28, -60, -32, 0,   -57, -38, -10, -60, -30, 16,   -60, -38, 10, -50, -36, 40,   -52, -37, 36, -20, -35, 44,
            -22, -38, 43, 4, -38, 52,   -6, -39.2f, 44.5f, 4, -37, 70,   3, -40.6f, 53, 3, -35, 84,   3, -41.5f, 62, 1, -30, 100,
            4, -39, 76, 3, -22, 100,
        };

        // ---------------------------------------------------------------- the Blue Hole (new): a shaft through every ocean zone
        public const float PitX = 300, PitZ = 0;
        public const float DeepY = -62;          // below this the garden terrain is solid rock and only the shaft is carved
        public const float FloorY = -420;        // abyssal plain at the bottom of the shaft
        public const float TrenchY = -560;       // floor of the hadal trench
        public const float TrenchHalfLen = 95;
        public static readonly Vector3 SunDir = new Vector3(0.27f, 1, -0.24f).normalized;

        /// <summary>Radius of the shaft at height y: a rounded rim, ledges at the zone boundaries, a narrow throat
        /// above the abyss and a bell-shaped cavern opening onto the abyssal plain.</summary>
        public static float PitRadius(float y)
        {
            float R = 98 + 14 * M.SS(-64, -46, y);
            R -= 6 * Below(y, -110, 2.5f) + 14 * Below(y, -160, 3) + 7 * Below(y, -230, 2.5f) + 13 * Below(y, -300, 3);
            R += 52 * M.SS(-318, -418, y);
            return R;
        }
        public static float Below(float y, float y0, float w) => M.SS(y0 + w, y0 - w, y);

        /// <summary>Centre line of the hadal trench (x as a function of z).</summary>
        public static float TrenchX(float z) => PitX + 14 * M.Sin(z * .022f + 1.3f) + 5 * M.Sin(z * .061f);

        // ---------------------------------------------------------------- the tropical beach (east, beyond the Blue Hole)
        // A wide crescent bay (first built on the far side of the Blue Hole; it now follows "Beach_Environment", see below): white-golden sand, turquoise shallows with sand bars,
        // a reef drop-off down to the shelf around the Blue Hole, and rocky headlands at both ends that close the bay.
        // The terrain only changes east of BeachX0 (blended in up to BeachX1); the garden, the Blue Hole and the trench
        // are untouched. AbyssalDensity.compute has an exact copy of these functions - keep them the same.
        public const float BeachX0 = 412, BeachX1 = 452, BeachZC = 8, BeachHalfLen = 200;

        /// <summary>0 = the original world, 1 = the beach (with a natural, noisy edge between them).</summary>
        public static float BeachBlend(float x, float z) => M.SS(BeachX0, BeachX1, x + 8 * (Noise.GFbm(x * .02f, 3, z * .02f, 2) - .5f));

        /// <summary>x of the waterline at z; 'headland' is 1 at the rocky points at both ends of the bay.</summary>
        public static float BeachShore(float z, out float headland)
        {
            float u = (z - BeachZC) / BeachHalfLen, au = Math.Min(Math.Abs(u), 1f);
            headland = M.SS(0.72f, 0.98f, Math.Abs(u));
            return 562 + 30 * (1 - au * au) + 6 * M.Sin(z * .031f) + 3 * M.Sin(z * .077f + 1.7f) - headland * 155;
        }

        /// <summary>Height of the beach ground (design units, sea level 0): dunes and hills inland, the sandy slope under water.</summary>
        public static float BeachHeight(float x, float z)
        {
            float s = x - BeachShore(z, out float hm);   // > 0 on land
            if (s >= 0)
            {
                float dune = Noise.GFbm(x * .035f, 7, z * .035f, 3) - .5f;
                float hills = .7f + .6f * Noise.GFbm(x * .012f, 3, z * .012f, 2);
                return 2.4f * (1 - (float)Math.Exp(-s / 30)) + 1.6f * dune * M.SS(12, 40, s) + 10 * M.SS(55, 170, s) * hills + hm * 7 * M.SS(0, 30, s);
            }
            float d = -s;   // distance out from the waterline
            float h = -(.045f * d + 5 * M.SS(30, 95, d) + 32 * M.SS(80, 165, d));
            h += .6f * M.Sin(d * .25f + z * .02f) * M.SS(10, 40, d) * (1 - M.SS(60, 90, d));       // sand bars
            h += .8f * (Noise.GFbm(x * .05f, 11, z * .05f, 2) - .5f) * M.SS(5, 30, d);              // uneven sand
            return h;
        }

        /// <summary>How much the water is tropical shallows here (for the turquoise tint): 0 in the original world, 1 in the bay.</summary>
        public static float BeachWater(float x, float z) => M.SS(BeachX0 + 30, BeachX1 + 70, x);

        // ---------------------------------------------------------------- where the bay is
        // The functions above are in the beach's OWN frame (where Build Tropical Beach first put it, with
        // "Beach_Environment" at the origin). The seabed follows that object: move or turn it in the scene and the
        // underwater bay goes with it the next time the world is built (press Play). Seabed Clearing objects (or the
        // ManaOne research platform) keep the sand down at their foot so they are not buried.
        // The ...At functions take ordinary DESIGN positions. AbyssalDensity.compute gets the same frame as uniforms.
        public const string BeachRootName = "Beach_Environment";
        static float bOX, bOZ, bC = 1, bS;
        /// <summary>Origin (xy, design space) and cos/sin of the yaw (zw) of the beach.</summary>
        public static Vector4 BeachFrame => new Vector4(bOX, bOZ, bC, bS);
        /// <summary>Seabed clearings: x, z, floor y, radius (design space); radius 0 = unused.</summary>
        public static readonly Vector4[] BeachPads = new Vector4[4];

        static void CaptureBeach(float s)
        {
            bOX = 0; bOZ = 0; bC = 1; bS = 0;
            for (int i = 0; i < BeachPads.Length; i++) BeachPads[i] = Vector4.zero;
            try
            {
                var root = GameObject.Find(BeachRootName);
                if (root != null)
                {
                    var t = root.transform; var f = t.rotation * Vector3.forward;
                    float yaw = Mathf.Atan2(f.x, f.z);
                    bOX = t.position.x / s; bOZ = t.position.z / s; bC = Mathf.Cos(yaw); bS = Mathf.Sin(yaw);
                }
                int n = 0;
                foreach (var c in UnityEngine.Object.FindObjectsByType<SeabedClearing>(FindObjectsSortMode.None))
                {
                    if (n >= BeachPads.Length || !c.isActiveAndEnabled) continue;
                    var p = c.transform.position;
                    BeachPads[n++] = new Vector4(p.x / s, p.z / s, (p.y + c.floorOffset) / s, Mathf.Max(1f, c.radius / s));
                }
                if (n == 0)
                {
                    var pf = GameObject.Find(SeabedClearing.PlatformName);
                    if (pf != null) { var p = pf.transform.position; BeachPads[0] = new Vector4(p.x / s, p.z / s, p.y / s, SeabedClearing.DefaultRadius / s); }
                }
            }
            catch (UnityException) { }   // not allowed here (e.g. during serialization): the beach stays where it was built
        }

        /// <summary>Design position -> the beach's own frame.</summary>
        public static void BeachLocal(float x, float z, out float lx, out float lz)
        {
            float dx = x - bOX, dz = z - bOZ;
            lx = bC * dx - bS * dz; lz = bS * dx + bC * dz;
        }
        public static float BeachLocalX(float x, float z) => bC * (x - bOX) - bS * (z - bOZ);
        /// <summary>The beach's own frame -> design position.</summary>
        public static Vector2 BeachToDesign(float lx, float lz) => new Vector2(bOX + bC * lx + bS * lz, bOZ - bS * lx + bC * lz);

        /// <summary>True where the beach can change the terrain (cheap test before BeachBlendAt).</summary>
        public static bool NearBeach(float x, float z, float margin = 6) => BeachLocalX(x, z) > BeachX0 - margin;
        public static float BeachBlendAt(float x, float z) { BeachLocal(x, z, out float lx, out float lz); return BeachBlend(lx, lz); }
        public static float BeachWaterAt(float x, float z) { BeachLocal(x, z, out float lx, out float lz); return BeachWater(lx, lz); }

        /// <summary>Height of the beach ground at a design position, with the seabed clearings dug in.</summary>
        public static float BeachGround(float x, float z)
        {
            BeachLocal(x, z, out float lx, out float lz);
            float h = BeachHeight(lx, lz);
            foreach (var c in BeachPads)
                if (c.w > 0) h = M.Mix(h, Math.Min(h, c.z), M.SS(2 * c.w, c.w, M.Hypot(x - c.x, z - c.y)));
            return h;
        }

        // ---------------------------------------------------------------- the voxel lattice
        public const float VS = 1.25f;
        public const float OX = -192, OY = -596, OZ = -192;
        public const int CN = 32;                // voxels per chunk side
        public const int CX = 22, CY = 15, CZ = 10;   // CX 17 -> 22: the lattice now reaches x = 688 for the tropical beach
        public static float MaxX => OX + CX * CN * VS;
        public static float MaxY => OY + CY * CN * VS;
        public static float MaxZ => OZ + CZ * CN * VS;

        // ---------------------------------------------------------------- culling cells (24 m x 40 m x 24 m)
        public const float CellW = 24, CellH = 40;
        public const int CellsX = 37, CellsY = 15, CellsZ = 17;   // 37 x 24 m covers the wider lattice
        public const int Cells = CellsX * CellsY * CellsZ;
        public static int CellOf(float x, float y, float z)
        {
            int cx = Mathf.Clamp(M.Floor((x - OX) / CellW), 0, CellsX - 1);
            int cy = Mathf.Clamp(M.Floor((y - OY) / CellH), 0, CellsY - 1);
            int cz = Mathf.Clamp(M.Floor((z - OZ) / CellW), 0, CellsZ - 1);
            return cx + CellsX * (cy + CellsY * cz);
        }
        public static Bounds CellBounds(int c)
        {
            int cx = c % CellsX, cy = (c / CellsX) % CellsY, cz = c / (CellsX * CellsY);
            var min = new Vector3(OX + cx * CellW, OY + cy * CellH, OZ + cz * CellW);
            var b = new Bounds(); b.SetMinMax(min, min + new Vector3(CellW, CellH, CellW));
            return b;
        }

        // ---------------------------------------------------------------- garden zones used by placement and the ground map
        public static float ZoneP(float x, float z) => M.SS(44, 26, M.Hypot(x - Purple.x, z - Purple.y));
        public static float MagAt(float x, float z)
        {
            float m = M.SS(0.54f, 0.66f, Noise.Fbm(x * 0.03f, 7, z * 0.03f, 3)) * 0.9f;
            for (int i = 0; i < Magenta.Length; i += 3) m = Mathf.Max(m, M.SS(Magenta[i + 2], Magenta[i + 2] * 0.45f, M.Hypot(x - Magenta[i], z - Magenta[i + 1])));
            // magenta ground cover only grows in the sunlit garden, not on the shelf around the Blue Hole
            m *= M.SS(170, 150, M.Hypot(x, z));
            return m * M.SS(0.3f, 0.55f, Noise.Fbm(x * 0.17f, 1, z * 0.17f, 2) + m * 0.25f);
        }
    }
}
