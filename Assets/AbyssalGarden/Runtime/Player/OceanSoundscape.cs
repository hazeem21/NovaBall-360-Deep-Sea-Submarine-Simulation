// Procedural underwater ambience, synthesized on the audio thread (no sound files), after the original audio.js:
// rumble, surface wash, water rush that follows your speed, a drone, bubbles, chimes and whale calls. With depth
// the surface sounds fade, the drone sinks, and the deep adds slow sonar-like pings, creaks and the roar of vents.
using System;
using UnityEngine;

namespace AbyssalGarden
{
    [RequireComponent(typeof(AudioListener))]
    public class OceanSoundscape : MonoBehaviour
    {
        [Range(0, 1)] public float volume = 0.8f;
        public bool muted;
        public AbyssalWorld world;

        // written on the main thread, read on the audio thread
        volatile float depth, spd, vent, level;
        Vector3 lastPos; bool hasLast;
        int sr = 48000;

        void Start() { sr = AudioSettings.outputSampleRate; }

        void Update()
        {
            if (InputBridge.Pressed(KeyCode.M)) muted = !muted;
            Vector3 p = transform.position; float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float v = hasLast ? (p - lastPos).magnitude / dt : 0; if (v > 120) v = 0;
            lastPos = p; hasLast = true;
            spd = Mathf.Lerp(spd, v, 1 - Mathf.Exp(-dt * 3));
            depth = p.y;
            float vd = 1e9f;
            if (world != null && world.VentLights != null) foreach (var l in world.VentLights) vd = Mathf.Min(vd, ((Vector3)l - p).magnitude);
            vent = Mathf.Clamp01(1 - vd / 90f);
            level = (muted || world == null || !world.Ready) ? 0 : volume * 0.78f;
        }

        // ---------------------------------------------------------------- DSP (audio thread)
        readonly System.Random rng = new System.Random(7);
        float R() => (float)rng.NextDouble();
        float RR(float a, float b) => a + (b - a) * R();
        double time; float gain;
        float brown1, brown2, brown3;
        struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public void Set(int type, float f, float q, int sr)
            {
                float w = 2 * Mathf.PI * Mathf.Clamp(f, 10, sr * 0.45f) / sr, cs = Mathf.Cos(w), al = Mathf.Sin(w) / (2 * q), a0 = 1 + al;
                if (type == 0) { b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = (1 - cs) / 2; } else { b0 = al; b1 = 0; b2 = -al; }
                b0 /= a0; b1 /= a0; b2 /= a0; a1 = -2 * cs / a0; a2 = (1 - al) / a0;
            }
            public float Run(float x) { float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; return y; }
        }
        Biquad rumF, washF, rushF, ventF; bool init; int ctr;
        struct Voice { public double f0, f1, dur, att, t, ph; public float vol, pan; public int shape; public bool on; }
        readonly Voice[] voices = new Voice[12];
        double tBub = 1.5, tChime = 5, tWhale = 12, tPing = 8, tCreak = 15;
        static readonly int[] NOTES = { 0, 2, 5, 7, 9, 12, 14, 17, 19 };
        static readonly double[] DRONE = { 73.42, 110, 164.81, 246.94, 369.99 }; // stacked fifths on D
        readonly double[] dronePh = new double[10];
        // Schroeder reverb
        readonly float[][] comb = { new float[1687], new float[1601], new float[2053], new float[2251] };
        readonly int[] combI = new int[4]; readonly float[] combLp = new float[4];
        readonly float[][] ap = { new float[347], new float[113] }; readonly int[] apI = new int[2];

        void Play(double f0, double f1, double dur, float vol, double att, int shape)
        {
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i].on) continue;
                voices[i] = new Voice { f0 = f0, f1 = f1, dur = dur, att = att, vol = vol, pan = RR(-0.7f, 0.7f), shape = shape, on = true };
                return;
            }
        }

        void OnAudioFilterRead(float[] data, int ch)
        {
            if (!init) { rumF.Set(0, 150, 0.7f, sr); washF.Set(1, 420, 0.5f, sr); rushF.Set(1, 300, 0.9f, sr); ventF.Set(0, 90, 0.8f, sr); init = true; }
            float y = depth, sh = Mathf.Clamp01(1 + y / 30f), deep = Mathf.Clamp01((-y - 60) / 200f), v = spd, vt = vent, lv = level;
            double dts = 1.0 / sr;
            if (((ctr++) & 7) == 0) { rushF.Set(1, 220 + v * 14, 0.9f, sr); }
            float rushG = 0.5f * Mathf.Pow(Mathf.Min(v / 26f, 1), 1.2f), washG = (0.25f + 0.55f * sh * sh) * (1 - deep);
            float droneShift = Mathf.Lerp(1, 0.66f, deep);
            int frames = data.Length / ch;
            // schedule events for this block
            double tEnd = time + frames * dts;
            if (tEnd > tBub) { double tt = tBub; int n = 1 + (int)(R() * R() * 6); while (n-- > 0) { float f = RR(380, 1300); Play(f, f * RR(1.4f, 2.2f), 0.05 + 40 / f, RR(0.03f, 0.08f) * (0.4f + 0.6f * (1 - deep)), 0.006, 0); tt += RR(0.07f, 0.2f); } tBub = tt + RR(0.5f, 5) * (1 + deep * 2); }
            if (tEnd > tChime) { if (deep < 0.6f) { double f = 440 * Math.Pow(2, NOTES[(int)(R() * 9)] / 12.0) * droneShift; Play(f, f, 5, RR(0.02f, 0.04f) * (1 - deep), 0.03, 0); } tChime = tEnd + RR(2.5f, 9); }
            if (tEnd > tWhale) { if (deep < 0.7f) { int n = 2 + (int)(R() * 2); for (int k = 0; k < n; k++) { float f = RR(170, 380) * droneShift, d = RR(1.6f, 3.2f); Play(f, f * RR(0.6f, 1.7f), d, 0.08f * (1 - deep * 0.6f), d * 0.4f, 1); } } tWhale = tEnd + RR(20, 50); }
            if (tEnd > tPing) { if (deep > 0.3f) { float f = RR(900, 1500); Play(f, f * 0.97f, 4, 0.025f * deep, 0.01, 0); } tPing = tEnd + RR(6, 16); }
            if (tEnd > tCreak) { if (deep > 0.4f) { float f = RR(45, 90); Play(f, f * RR(0.7f, 1.3f), RR(2, 4), 0.06f * deep, 0.8, 1); } tCreak = tEnd + RR(14, 35); }

            for (int i = 0; i < frames; i++)
            {
                time += dts;
                gain += (lv - gain) * 0.0002f;
                float w1 = R() * 2 - 1, w2 = R() * 2 - 1, w3 = R() * 2 - 1;
                brown1 = (brown1 + 0.02f * w1) / 1.02f; brown2 = (brown2 + 0.02f * w2) / 1.02f; brown3 = (brown3 + 0.02f * w3) / 1.02f;
                float t = (float)time;
                float rum = rumF.Run(brown1 * 3.5f) * (0.34f + 0.11f * Mathf.Sin(t * 0.44f) + 0.08f * Mathf.Sin(t * 0.71f)) * (1 + deep * 0.6f);
                float wash = washF.Run(brown2 * 3.5f) * washG * (1 + 0.3f * Mathf.Sin(t * 0.57f) + 0.25f * Mathf.Sin(t * 0.95f));
                float rush = rushF.Run(brown3 * 3.5f) * rushG;
                float vnt = ventF.Run((brown1 + brown3) * 4f) * vt * 0.9f;
                float pad = 0;
                for (int k = 0; k < 5; k++)
                {
                    double f = DRONE[k] * droneShift;
                    dronePh[k * 2] += f * dts; dronePh[k * 2 + 1] += (f + 0.05 + k * 0.012) * dts;
                    pad += (float)(Math.Sin(dronePh[k * 2] * 2 * Math.PI) + Math.Sin(dronePh[k * 2 + 1] * 2 * Math.PI)) * (0.022f - k * 0.003f);
                }
                float l = 0, r = 0, wet = pad * 1.5f;
                for (int k = 0; k < voices.Length; k++)
                {
                    ref Voice vc = ref voices[k];
                    if (!vc.on) continue;
                    vc.t += dts;
                    double fr = vc.f0 * Math.Pow(vc.f1 / vc.f0, Math.Min(vc.t / vc.dur, 1));
                    vc.ph += fr * dts;
                    double env = vc.t < vc.att ? vc.t / vc.att : Math.Exp(-(vc.t - vc.att) / Math.Max((vc.dur - vc.att) / 5, 1e-3));
                    float s = vc.shape == 0 ? (float)Math.Sin(vc.ph * 2 * Math.PI) : (float)(2 * Math.Abs(2 * (vc.ph - Math.Floor(vc.ph + 0.5))) - 1);
                    s *= (float)env * vc.vol;
                    l += s * (1 - vc.pan) * 0.5f; r += s * (1 + vc.pan) * 0.5f; wet += s * (vc.shape == 1 ? 2f : 1.2f);
                    if (vc.t > vc.dur * 2.5) vc.on = false;
                }
                // reverb
                float rv = 0;
                for (int k = 0; k < 4; k++)
                {
                    var buf = comb[k]; int ix = combI[k]; float o = buf[ix];
                    combLp[k] = o * 0.6f + combLp[k] * 0.4f;
                    buf[ix] = wet * 0.25f + combLp[k] * (0.82f + deep * 0.08f);
                    combI[k] = (ix + 1) % buf.Length; rv += o;
                }
                for (int k = 0; k < 2; k++) { var buf = ap[k]; int ix = apI[k]; float o = buf[ix]; float x = rv + o * 0.5f; buf[ix] = x; rv = o - x * 0.5f; apI[k] = (ix + 1) % buf.Length; }
                float mono = rum + wash + rush + vnt + pad;
                l = (float)Math.Tanh((l + mono + rv * 0.35f) * gain) * 0.9f; r = (float)Math.Tanh((r + mono + rv * 0.35f) * gain) * 0.9f;
                int o2 = i * ch;
                data[o2] += l; if (ch > 1) data[o2 + 1] += r;
                for (int c = 2; c < ch; c++) data[o2 + c] += (l + r) * 0.5f;
            }
        }
    }
}
