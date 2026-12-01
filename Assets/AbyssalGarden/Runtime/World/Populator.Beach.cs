// Dresses the seabed of the tropical bay (Layout.BeachGround, wherever "Beach_Environment" was moved): seagrass meadows on the sand, a colourful coral and
// sponge reef along the shallows and the drop-off, rocks and rubble, and small schools of reef fish.
// Everything goes into the same GPU-instanced layers as the garden, so it gets the same caustics, light and water.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    public sealed partial class Populator
    {
        /// <param name="coral">How much coral / sponges / rocks (1 = normal).</param>
        /// <param name="plants">How much seagrass (1 = normal).</param>
        public void Beach(float coral, float plants)
        {
            // terrain vertices of the bay's seabed (under water, above the shelf)
            var bv = new List<int>();
            for (int i = 0; i < wp.Length; i++)
            {
                var p = wp[i];
                if (p.y < -0.6f && p.y > -50 && Layout.BeachLocalX(p.x, p.z) > Layout.BeachX0 + 4) bv.Add(i);
            }
            if (bv.Count == 0) return;
            int Pick() => bv[ri(bv.Count)];

            // --- seagrass meadows: patches on the flat sand of the shallows (bright green, swaying)
            Rnd.Seed(101);
            int grass = (int)(220000 * plants);
            for (int i = 0; i < grass; i++)
            {
                int k = Pick(); if (wn[k].y < 0.85f) continue;
                float x = wp[k].x + rr(-0.6f, 0.6f), z = wp[k].z + rr(-0.6f, 0.6f), y = wp[k].y;
                if (y < -18 || y > -0.9f) continue;
                float patch = M.SS(0.47f, 0.62f, Noise.Fbm(x * 0.06f, 4, z * 0.06f, 3));
                if (rnd() > patch * 0.9f) continue;
                for (int j = 0; j < 3; j++)
                {
                    float ox = rr(-0.15f, 0.15f), oz = rr(-0.15f, 0.15f), L = rr(0.35f, 1.0f), yaw = rnd() * M.TAU, tilt = rr(0.05f, 0.45f), wid = rr(0.04f, 0.07f);
                    Leaf(W.LeavesSmall, x + ox, y - 0.05f, z + oz, L, yaw, tilt, wid, 0, rnd() < 0.8f ? LeafType.Grass : LeafType.Teal, rnd(), rnd(), rr(0.4f, 0.9f));
                }
            }

            // --- coral and sponge clusters on the reef (shallows to the drop-off), more where the reef noise is high
            Rnd.Seed(102);
            int clusters = 0, wanted = (int)(1800 * coral);
            for (int i = 0; i < 400000 && clusters < wanted; i++)
            {
                int k = Pick(); float x = wp[k].x, y = wp[k].y, z = wp[k].z;
                if (y > -2.2f || y < -30 || wn[k].y < -0.2f) continue;
                float reef = M.SS(0.42f, 0.6f, Noise.Fbm(x * 0.035f, 2, z * 0.035f, 3)) + (wn[k].y < 0.8f ? 0.35f : 0);
                if (rnd() > reef) continue;
                clusters++;
                Vector3 n0 = wn[k]; Tangent(n0, out var t1, out var t2);
                bool isCoral = rnd() < 0.7f; int cnt = isCoral ? 3 + ri(6) : 3 + ri(7); float sd = rnd();
                for (int j = 0; j < cnt; j++)
                {
                    float a = rr(-1, 1) * (0.6f + cnt * 0.15f), b = rr(-1, 1) * (0.6f + cnt * 0.15f);
                    if (!Snap(x + t1.x * a + t2.x * b, y + t1.y * a + t2.y * b, z + t1.z * a + t2.z * b, n0, out var sp, out var sn)) continue;
                    float ux = sn.x, uy = sn.y + (isCoral ? 0.9f : 1.1f), uz = sn.z; float l = M.Hypot(ux, uy, uz); ux /= l; uy /= l; uz /= l;
                    var q = M.QMul(M.QFromY(ux, uy, uz), M.QAxis(0, 1, 0, rnd() * M.TAU));
                    float sc = isCoral ? rr(0.5f, 1.6f) : rr(0.35f, 1.0f) * (rnd() < 0.12f ? 1.7f : 1);
                    int mesh = isCoral ? 7 + ri(3) : 4 + ri(3);
                    Solid(mesh, sp.x - ux * 0.12f * sc, sp.y - uy * 0.12f * sc, sp.z - uz * 0.12f * sc, sc, q, isCoral ? Mat.Coral : Mat.Sponge, fract(sd + rr(-0.05f, 0.05f)), 1, 0);
                }
            }

            // --- rocks: outcrops along the reef and rubble on the sand
            Rnd.Seed(103);
            int rocks = (int)(9000 * coral);
            for (int i = 0; i < rocks; i++)
            {
                int k = Pick(); float x = wp[k].x, y = wp[k].y, z = wp[k].z, ny = wn[k].y;
                if (y > -1.2f) continue;
                float rocky = M.SS(0.5f, 0.66f, Noise.Fbm(x * 0.05f, 6, z * 0.05f, 2)) + (ny < 0.85f ? 0.4f : 0);
                if (rnd() > rocky) continue;
                float sc = (0.35f + 2.2f * M.Pow(rnd(), 2.4f)) * (ny > 0.85f ? 0.7f : 1); var q = M.QRand();
                int ci = (sc > 1.15f ? 3 : 0) + ri(3);
                WorldContent.Push12(W.Chunks[ci].At(x, y, z), x - wn[k].x * sc * 0.3f, y - ny * sc * 0.3f, z - wn[k].z * sc * 0.3f, sc, q, Mat.Rock, rnd(), sc > 1.15f ? 0 : 96, 0);
            }
            Rnd.Seed(104);
            for (int i = 0; i < 60000 * coral; i++)
            {   // shells and pebbles
                int k = Pick(); if (wn[k].y < 0.85f) continue;
                float x = wp[k].x + rr(-0.6f, 0.6f), z = wp[k].z + rr(-0.6f, 0.6f), y = wp[k].y;
                float sc = 0.05f + 0.22f * M.Pow(rnd(), 2); var q = M.QRand();
                if ((nth++ % W.Thin) == 0) WorldContent.Push12(W.Chunks[6].At(x, y, z), x, y - sc * 0.25f, z, sc, q, Mat.Rock, rnd(), 44, 0);
            }

            // --- small reef fish: schools circling over the shallows and along the reef
            Rnd.Seed(105);
            for (int s = 0; s < 10; s++)
            {
                float lz = rr(-150, 160);   // in the beach's own frame, then to the design position
                float shore = Layout.BeachShore(lz, out _);
                var at = Layout.BeachToDesign(shore - rr(20, 110), lz);
                float x = at.x, z = at.y;
                float floor = Layout.BeachGround(x, z);
                if (floor > -9) continue;   // too shallow: the school weaves up and down about 4 m
                float y = Math.Min(-3.5f, floor + rr(4.5f, 6f));
                float R = rr(6, 14), size = rr(0.18f, 0.28f), dir = rnd() < 0.5f ? -1 : 1, ss = rnd();
                int count = 160 + ri(160);
                for (int i = 0; i < count; i++) WorldContent.Push8(W.Fish, x, y, z, R, rnd(), dir * 1.9f / R, size, ss);
            }
        }
    }
}
