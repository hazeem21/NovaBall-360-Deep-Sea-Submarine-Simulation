// The deep zones of the Blue Hole: twilight sea fans and sea whips, midnight basalt and bioluminescent fronds,
// abyssal vents with chimneys, tube worms and glass sponges, and the glowing garden at the bottom of the hadal trench.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalGarden
{
    public sealed partial class Populator
    {
        public List<Vector4> TubeTips; // tube sponge openings (mesh space), for tube-worm plumes

        int PickZone(int z) { var l = zoneVerts[z]; return l.Count == 0 ? -1 : l[ri(l.Count)]; }

        bool InShaft(float x, float y, float z, float margin)
        {
            float r = M.Hypot(x - Layout.PitX, z - Layout.PitZ);
            return r < Layout.PitRadius(y) - margin && F.Sample(x, y, z) < -2;
        }

        /// <summary>A tuft of leaves fanned around the surface normal.</summary>
        void Tuft(float x, float y, float z, Vector3 n, int count, int type, float lmin, float lmax, float wmin, float wmax, float spread, float tiltMin, float tiltMax, float sway = 0)
        {
            float yaw0 = M.Atan2(n.z, n.x);
            bool wall = Mathf.Abs(n.y) < 0.6f;
            for (int j = 0; j < count; j++)
            {
                float L = rr(lmin, lmax);
                float yaw = wall ? yaw0 + rr(-spread, spread) : rnd() * M.TAU;
                float tilt = rr(tiltMin, tiltMax);
                float wid = rr(wmin, wmax), s1 = rnd(), s2 = rnd(), bend = rr(0.3f, 0.75f);
                float ox = rr(-0.25f, 0.25f), oz = rr(-0.25f, 0.25f);
                Leaf(W.LeavesBig, x + ox - n.x * 0.05f, y - n.y * 0.05f, z + oz - n.z * 0.05f, L, yaw, tilt, wid, sway, type, s1, s2, bend);
            }
        }

        static Quaternion UpRot(Vector3 n, float upBias, float yaw)
        {
            float ux = n.x, uy = n.y + upBias, uz = n.z; float l = M.Hypot(ux, uy, uz);
            return M.QMul(M.QFromY(ux / l, uy / l, uz / l), M.QAxis(0, 1, 0, yaw));
        }

        public void Deep()
        {
            // ================================================================ twilight zone (200-1000 m): sea fans, sponges, sea whips
            Rnd.Seed(20);
            for (int i = 0; i < 2600; i++)
            {
                int k = PickZone(0); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (n.y < -0.3f) continue;
                float u = rnd();
                if (Mathf.Abs(n.y) < 0.55f && u < 0.55f)
                { // sea fan growing out of the wall
                    float sc = rr(0.9f, 2.6f);
                    Prop(W.Props[4], p.x - n.x * 0.1f, p.y, p.z - n.z * 0.1f, sc, UpRot(n, 1.4f, M.Atan2(n.x, n.z) + M.PI / 2 + rr(-0.4f, 0.4f)), Mat.Coral, rnd(), 1, 0);
                }
                else if (n.y > 0.55f)
                { // sponges on the ledges
                    int mesh = ri(3); float sc = rr(0.5f, 1.4f) * (rnd() < 0.15f ? 1.8f : 1);
                    Prop(W.Props[mesh], p.x, p.y - 0.1f, p.z, sc, UpRot(n, 1.1f, rnd() * M.TAU), Mat.Sponge, rnd(), 1, 0);
                }
            }
            Rnd.Seed(21);
            for (int i = 0; i < 1400; i++)
            {
                int k = PickZone(0); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (n.y < -0.4f) continue;
                if (rnd() < 0.6f) Tuft(p.x, p.y, p.z, n, 4 + ri(6), LeafType.SeaWhip, 1.2f, 3.4f, 0.03f, 0.06f, 0.5f, 0.05f, 0.5f);
                else Tuft(p.x, p.y, p.z, n, 6 + ri(5), LeafType.Crinoid, 0.25f, 0.55f, 0.03f, 0.05f, 1.2f, 0.6f, 1.4f);
            }
            Rnd.Seed(22);
            for (int i = 0; i < 5000; i++)
            {
                int k = PickZone(0); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                float sc = (0.35f + 2.0f * M.Pow(rnd(), 2.6f)); var q = M.QRand();
                int ci = (sc > 1.15f ? 3 : 0) + ri(3);
                WorldContent.Push12(W.Chunks[ci].At(p.x, p.y, p.z), p.x - n.x * sc * 0.3f, p.y - n.y * sc * 0.3f, p.z - n.z * sc * 0.3f, sc, q, Mat.Rock, rnd(), sc > 1.15f ? 0 : 96, 0);
            }

            // ================================================================ midnight zone (1000-4000 m): basalt, glowing fronds, crystals
            Rnd.Seed(30);
            int basalt = 0;
            for (int i = 0; i < 40000 && basalt < 220; i++)
            {
                int k = PickZone(1); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (n.y < 0.78f) continue;
                basalt++;
                float sc = rr(1.0f, 2.3f);
                Prop(W.Basalt[ri(3)], p.x, p.y - 0.2f, p.z, sc, UpRot(n, 3, rnd() * M.TAU), Mat.Basalt, rnd(), 1, 0);
            }
            Rnd.Seed(31);
            for (int i = 0; i < 1800; i++)
            {
                int k = PickZone(1); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                float u = rnd();
                if (n.y < -0.35f) Tuft(p.x, p.y, p.z, n, 8 + ri(10), u < 0.7f ? LeafType.GlowCyan : LeafType.GlowMagenta, 0.6f, 2.2f, 0.05f, 0.1f, 0.4f, M.PI - 0.4f, M.PI); // hanging glow curtains
                else if (u < 0.55f) Tuft(p.x, p.y, p.z, n, 6 + ri(10), LeafType.GlowCyan, 0.4f, 1.6f, 0.05f, 0.11f, 0.7f, 0.1f, 0.8f);
                else if (u < 0.75f) Tuft(p.x, p.y, p.z, n, 6 + ri(6), LeafType.Crinoid, 0.25f, 0.6f, 0.03f, 0.05f, 1.2f, 0.6f, 1.5f);
                else if (u < 0.85f) Tuft(p.x, p.y, p.z, n, 5 + ri(6), LeafType.GlowMagenta, 0.3f, 1.2f, 0.05f, 0.1f, 0.7f, 0.1f, 0.8f);
            }
            Rnd.Seed(32);
            for (int i = 0; i < 260; i++)
            {
                int k = PickZone(1); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (n.y < -0.2f) continue;
                Prop(W.Crystals[ri(2)], p.x, p.y - 0.1f, p.z, rr(0.6f, 1.8f), UpRot(n, 0.6f, rnd() * M.TAU), Mat.Crystal, rnd(), 1, 0);
            }
            Rnd.Seed(33);
            for (int i = 0; i < 4000; i++)
            {
                int k = PickZone(1); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                float sc = (0.35f + 2.0f * M.Pow(rnd(), 2.6f)); var q = M.QRand();
                int ci = (sc > 1.15f ? 3 : 0) + ri(3);
                WorldContent.Push12(W.Chunks[ci].At(p.x, p.y, p.z), p.x - n.x * sc * 0.3f, p.y - n.y * sc * 0.3f, p.z - n.z * sc * 0.3f, sc, q, Mat.Rock, rnd(), sc > 1.15f ? 0 : 96, 0);
            }

            // ================================================================ abyssal zone (4000-6000 m): the plain, vents, tube worms, glass sponges
            Rnd.Seed(40);
            var vents = new List<Vector3>();
            for (int tries = 0; tries < 400 && vents.Count < 7; tries++)
            {
                float a = rnd() * M.TAU, r = rr(30, 88), x = Layout.PitX + M.Cos(a) * r, z = Layout.PitZ + M.Sin(a) * r;
                if (Mathf.Abs(x - Layout.TrenchX(z)) < 34 && Mathf.Abs(z - Layout.PitZ) < Layout.TrenchHalfLen + 10) continue;
                bool close = false; foreach (var v in vents) if (M.Hypot(v.x - x, v.z - z) < 30) close = true;
                if (close) continue;
                float y = FloorAbove(x, z, -432);
                if (y < -430 || y > -405) continue;
                vents.Add(new Vector3(x, y, z));
            }
            TubeTips ??= new List<Vector4>();
            foreach (var v in vents)
            {
                int nc = 2 + ri(3);
                for (int c = 0; c < nc; c++)
                {
                    float a = rnd() * M.TAU, r = c == 0 ? 0 : rr(2.5f, 7), x = v.x + M.Cos(a) * r, z = v.z + M.Sin(a) * r;
                    float y = FloorAbove(x, z, -432); float sc = c == 0 ? rr(1.4f, 2.0f) : rr(0.7f, 1.4f);
                    Prop(W.Chimneys, x, y - 0.4f, z, sc, M.QMul(M.QAxis(0, 1, 0, rnd() * M.TAU), M.QAxis(1, 0, 0, rr(-0.06f, 0.06f))), Mat.Chimney, rnd(), 1, 0);
                    float top = y - 0.4f + 5.85f * sc;
                    if (W.VentLights.Count < 8 && c == 0) W.VentLights.Add(new Vector4(x, top + 0.5f, z, 1.6f * sc));
                    WorldContent.Push8(W.Glows, x, top + 0.2f, z, 1.2f * sc, 1.0f, 0.38f, 0.1f, rnd());
                    int puffs = 70;
                    for (int s = 0; s < puffs; s++) WorldContent.Push8(W.Smoke, x, top, z, rr(0.7f, 1.4f) * sc, rnd(), rr(0.9f, 1.6f), rr(22, 36), rr(0.6f, 1.4f));
                }
                // tube worms around the vent, with red plumes at the openings
                int nw = 8 + ri(6);
                for (int w = 0; w < nw; w++)
                {
                    float a = rnd() * M.TAU, r = rr(3, 11), x = v.x + M.Cos(a) * r, z = v.z + M.Sin(a) * r;
                    float y = FloorAbove(x, z, -432); float sc = rr(1.4f, 2.6f);
                    var q = M.QAxis(0, 1, 0, rnd() * M.TAU);
                    Prop(W.Props[5], x, y - 0.05f, z, sc, q, Mat.WormTube, rnd(), 1, 0);
                    foreach (var tip in TubeTips)
                    {
                        Vector3 tp = new Vector3(x, y - 0.05f, z) + q * (new Vector3(tip.x, tip.y, tip.z) * sc);
                        int np = 5 + ri(3);
                        for (int j = 0; j < np; j++) { float L = rr(0.1f, 0.2f) * sc, yaw = j / (float)np * M.TAU + rr(-0.3f, 0.3f), tilt = rr(0.35f, 0.9f), wid = rr(0.035f, 0.06f) * sc, s1 = rnd(), s2 = rnd(); Leaf(W.LeavesSmall, tp.x, tp.y, tp.z, L, yaw, tilt, wid, 0, LeafType.WormPlume, s1, s2, rr(0.4f, 0.8f)); }
                    }
                }
                // warm motes drifting over the vent field
                for (int g = 0; g < 160; g++) { float gx = v.x + rr(-12, 12), gz = v.z + rr(-12, 12), gy = v.y + rr(0.5f, 10); Glint(gx, gy, gz, 0, rnd(), 0.05f + rnd() * 0.2f, rr(0.02f, 0.05f), 1); }
            }
            Rnd.Seed(41);
            for (int i = 0; i < 9000; i++)
            {
                int k = PickZone(2); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (n.y < 0.8f || p.y > -400) continue;
                if (NearVent(vents, p, 14)) continue;
                if (rnd() < 0.05f) Prop(W.Glass, p.x, p.y - 0.15f, p.z, rr(0.9f, 2.4f), UpRot(n, 2, rnd() * M.TAU), Mat.Glass, rnd(), 1, 0);
            }
            Rnd.Seed(42);
            for (int i = 0; i < 90000; i++)
            { // manganese nodules on the sediment
                int k = PickZone(2); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (n.y < 0.85f || p.y > -400) continue;
                float x = p.x + rr(-0.8f, 0.8f), z = p.z + rr(-0.8f, 0.8f), sc = 0.06f + 0.22f * M.Pow(rnd(), 1.6f); var q = M.QRand(); float sd = rnd();
                if ((nth++ % W.Thin) == 0) WorldContent.Push12(W.Nodules.At(x, p.y, z), x, p.y - sc * 0.3f, z, sc, q, Mat.Nodule, sd, 40, 0);
            }
            Rnd.Seed(43);
            for (int i = 0; i < 900; i++)
            {
                int k = PickZone(2); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (p.y < -405 || n.y < -0.5f) continue; // the cavern walls
                float u = rnd();
                if (u < 0.45f) Tuft(p.x, p.y, p.z, n, 5 + ri(6), LeafType.Crinoid, 0.3f, 0.7f, 0.03f, 0.05f, 1.2f, 0.6f, 1.5f);
                else if (u < 0.7f) Tuft(p.x, p.y, p.z, n, 6 + ri(8), LeafType.GlowCyan, 0.4f, 1.4f, 0.05f, 0.1f, 0.7f, 0.1f, 0.9f);
            }

            // ================================================================ hadal zone (6000-11000 m): the trench and its glowing garden
            Rnd.Seed(50);
            var floorV = new List<int>();
            foreach (int k in zoneVerts[3]) if (wp[k].y < -536 && wn[k].y > 0.55f) floorV.Add(k);
            for (int i = 0; i < 2600 && floorV.Count > 0; i++)
            { // the glowing garden on the trench floor: fronds, anemones, crystals and drifting motes
                int k = floorV[ri(floorV.Count)];
                Vector3 p = wp[k] + new Vector3(rr(-0.6f, 0.6f), 0, rr(-0.6f, 0.6f)), n = wn[k];
                float u = rnd();
                if (u < 0.5f) Tuft(p.x, p.y, p.z, n, 8 + ri(12), rnd() < 0.55f ? LeafType.GlowCyan : LeafType.GlowMagenta, 0.5f, 2.4f, 0.06f, 0.14f, 0.8f, 0.05f, 0.7f, 0.6f);
                else if (u < 0.85f) Tuft(p.x, p.y, p.z, n, 14 + ri(10), LeafType.Anemone, 0.18f, 0.5f, 0.03f, 0.05f, 1.2f, 0.5f, 1.3f);
                else if (u < 0.9f) Prop(W.Crystals[ri(2)], p.x, p.y - 0.1f, p.z, rr(0.8f, 2.4f), UpRot(n, 0.8f, rnd() * M.TAU), Mat.Crystal, rnd(), 1, 0);
                if (rnd() < 0.6f) Glint(p.x + rr(-1.5f, 1.5f), p.y + rr(0.3f, 4.5f), p.z + rr(-1.5f, 1.5f), 0, rnd(), rnd(), rr(0.02f, 0.05f), 1);
            }
            for (int i = 0; i < 5000; i++)
            { // the trench walls
                int k = PickZone(3); if (k < 0) break;
                Vector3 p = wp[k], n = wn[k];
                if (p.y < -536 && n.y > 0.55f) continue;
                float u = rnd();
                if (n.y > -0.5f && u < 0.25f) Tuft(p.x, p.y, p.z, n, 5 + ri(6), rnd() < 0.7f ? LeafType.GlowCyan : LeafType.Crinoid, 0.3f, 1.0f, 0.04f, 0.08f, 0.7f, 0.1f, 0.9f);
                else if (n.y < -0.5f && u < 0.2f) Tuft(p.x, p.y, p.z, n, 6 + ri(8), LeafType.GlowMagenta, 0.4f, 1.3f, 0.05f, 0.09f, 0.4f, M.PI - 0.4f, M.PI);
            }
            // the stone fluke's twin stands at the bottom of the trench
            float fz = 6, fx = Layout.TrenchX(fz);
            float fy = FloorAbove(fx, fz, -575);
            Solid(10, fx, fy - 0.8f, fz, 0.9f, M.QMul(M.QAxis(0, 1, 0, 2.6f), M.QMul(M.QAxis(0, 0, 1, -0.12f), M.QAxis(1, 0, 0, 0.22f))), Mat.Fluke, 0.8f, 1, 0);

            // ================================================================ deep creatures
            Rnd.Seed(60);
            float[] LS = { -82, -108, -136, -176, -206, -248, -272, -292, -150, -226 };
            foreach (float y in LS)
            {
                float R = Math.Min(rr(26, 62), Layout.PitRadius(y) - 18), cx = Layout.PitX + rr(-10, 10), cz = Layout.PitZ + rr(-10, 10), dir = rnd() < 0.5f ? -1 : 1, ss = rnd();
                for (int i = 0; i < 170; i++) WorldContent.Push8(W.Lantern, cx, y, cz, R, rnd(), dir * 2.4f / R, rr(0.45f, 0.7f), ss);
            }
            for (int i = 0; i < 44; i++)
            {
                float y = rr(-405, -168); var p = RandomInShaft(y, 14);
                float dir = rnd() < 0.5f ? -1 : 1, R = rr(3, 9);
                WorldContent.Push8(W.Anglers, p.x, y, p.z, R, rnd(), dir * 0.32f / R, rr(1.3f, 2.4f), rnd());
            }
            foreach (float tzc in new[] { -40f, 30f })
            {
                float ss = rnd();
                for (int i = 0; i < 70; i++) WorldContent.Push8(W.Snailfish, Layout.TrenchX(tzc), -549, tzc, 9, rnd(), (rnd() < 0.5f ? -1 : 1) * 0.6f / 9, rr(0.5f, 0.75f), ss);
            }
            void Jellies(int n, float y0, float y1, float s0, float s1, float hueA, float hueB, float glow)
            {
                for (int i = 0; i < n; i++)
                {
                    float y = rr(y1, y0); var p = RandomInShaft(y, 10);
                    float hue = rnd() < 0.5f ? hueA : hueB;
                    WorldContent.Push8(W.Jellies, p.x, y, p.z, rr(s0, s1), rnd(), rr(0.6f, 1.4f), hue + rr(-0.04f, 0.04f), glow * rr(0.6f, 1.2f));
                }
            }
            Jellies(130, -66, -158, 0.25f, 0.8f, 0.55f, 0.6f, 0.12f);   // pale moon jellies
            Jellies(170, -165, -298, 0.3f, 1.3f, 0.0f, 0.78f, 1.0f);   // deep red atollas and violet jellies
            Jellies(60, -305, -410, 0.4f, 1.5f, 0.5f, 0.85f, 0.85f);
            for (int i = 0; i < 36; i++)
            {
                float z = rr(-70, 70), x = Layout.TrenchX(z) + rr(-3, 3), y = rr(-548, -440);
                WorldContent.Push8(W.Jellies, x, y, z, rr(0.2f, 0.6f), rnd(), rr(0.2f, 0.5f), rnd() < 0.5f ? 0.48f : 0.9f, rr(0.8f, 1.3f));
            }

            // ================================================================ deep viewpoints (keys 7, 8, 9, 0, minus)
            void View(string name, Vector3 pos, Vector3 look)
            {
                // nudge toward the shaft axis until the spot is open water
                for (int k = 0; k < 40 && F.Sample(pos.x, pos.y, pos.z) > -1.2f; k++) { var c = new Vector3(Layout.PitX, pos.y, Layout.PitZ); pos = Vector3.MoveTowards(pos, c, 1.5f); }
                W.ViewPos.Add(pos); W.ViewLook.Add(look); W.ViewName.Add(name);
            }
            float X = Layout.PitX, Z = Layout.PitZ;
            View("Blue Hole Rim", new Vector3(X - 124, -37, -14), new Vector3(X - 30, -82, 12));
            View("Twilight Ledge", new Vector3(X - 80, -104, -6), new Vector3(X - 68, -113, 42));
            View("Midnight Wall", new Vector3(X - 50, -222, -24), new Vector3(X - 70, -232, 24));
            var v0 = vents.Count > 0 ? vents[0] : new Vector3(X + 50, -420, 40);
            Vector3 vd = new Vector3(v0.x - X, 0, v0.z - Z).normalized;
            View("Abyssal Vents", v0 - vd * 22 + new Vector3(0, 12, 0) + Vector3.Cross(vd, Vector3.up) * 6, v0 + new Vector3(0, 5, 0));
            View("Hadal Garden", new Vector3(Layout.TrenchX(-24), -544, -24), new Vector3(fx, fy + 4, fz));
        }

        float FloorAbove(float x, float z, float minY)
        {
            F.FloorsAt(x, z, fl);
            for (int i = fl.Count - 2; i >= 0; i -= 2) if (fl[i] > minY) return fl[i];
            return fl.Count > 0 ? fl[fl.Count - 2] : minY;
        }
        static bool NearVent(List<Vector3> vents, Vector3 p, float r) { foreach (var v in vents) if (M.Hypot(v.x - p.x, v.z - p.z) < r) return true; return false; }
        Vector3 RandomInShaft(float y, float margin)
        {
            float R = Layout.PitRadius(y) - margin;
            for (int k = 0; k < 30; k++)
            {
                float a = rnd() * M.TAU, r = M.Sqrt(rnd()) * R, x = Layout.PitX + M.Cos(a) * r, z = Layout.PitZ + M.Sin(a) * r;
                if (F.Sample(x, y, z) < -3) return new Vector3(x, y, z);
            }
            return new Vector3(Layout.PitX, y, Layout.PitZ);
        }
    }
}
