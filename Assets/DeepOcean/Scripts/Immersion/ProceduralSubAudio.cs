using UnityEngine;

/// <summary>
/// Synthesises the submarine's sounds in code (no audio files): engine hum, pumps, water flow, electronics,
/// propeller wash, hydraulic servos, deep-ocean rumble, hull creaks, impacts, alarms, sonar warnings and the
/// megalodon tension sounds. Loops are made seamless. Everything is low, heavy and muffled - water-borne
/// machinery, not jet engines.
/// </summary>
public static class ProceduralSubAudio
{
    static int SR => Mathf.Clamp(AudioSettings.outputSampleRate, 22050, 48000);

    // ------------------------------------------------------------------ tiny DSP helpers
    struct OnePole
    {
        float y;
        public float Low(float x, float cutoff, int sr) { y += (1f - Mathf.Exp(-2f * Mathf.PI * cutoff / sr)) * (x - y); return y; }
    }

    /// <summary>State-variable filter (band-pass with resonance).</summary>
    struct Svf
    {
        float low, band;
        public float Band(float x, float freq, float q, int sr)
        {
            float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(freq, sr * 0.2f) / sr);
            low += f * band;
            float high = x - low - band / Mathf.Max(0.5f, q);
            band += f * high;
            return band;
        }
    }

    static float[] Buffer(float seconds, float extra = 0f) => new float[Mathf.CeilToInt((seconds + extra) * SR)];

    /// <summary>Crossfades the tail into the head so the clip loops without a click, then trims it.</summary>
    static float[] MakeSeamless(float[] raw, float seconds, float fade)
    {
        int n = Mathf.RoundToInt(seconds * SR), f = Mathf.Min(Mathf.RoundToInt(fade * SR), raw.Length - n);
        var o = new float[n];
        System.Array.Copy(raw, o, n);
        for (int i = 0; i < f; i++)
        {
            float t = (float)i / f;
            o[i] = raw[i] * Mathf.Sqrt(t) + raw[n + i] * Mathf.Sqrt(1f - t);
        }
        return o;
    }

    static void Normalise(float[] s, float peak = 0.9f)
    {
        float m = 0f;
        foreach (float v in s) m = Mathf.Max(m, Mathf.Abs(v));
        if (m < 1e-6f) return;
        float k = peak / m;
        for (int i = 0; i < s.Length; i++) s[i] *= k;
    }

    static AudioClip Clip(string name, float[] s)
    {
        var c = AudioClip.Create(name, s.Length, 1, SR, false);
        c.SetData(s, 0);
        return c;
    }

    static void Fade(float[] s, float inSec, float outSec)
    {
        int a = Mathf.Min(s.Length, Mathf.RoundToInt(inSec * SR)), b = Mathf.Min(s.Length, Mathf.RoundToInt(outSec * SR));
        for (int i = 0; i < a; i++) s[i] *= (float)i / a;
        for (int i = 0; i < b; i++) s[s.Length - 1 - i] *= (float)i / b;
    }

    static float Tau => Mathf.PI * 2f;

    // ------------------------------------------------------------------ loops
    /// <summary>Low diesel-electric hum: a 46 Hz fundamental with harmonics, a slow pump pulse and rumble.</summary>
    public static AudioClip EngineHum(int seed = 1)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 4f;
        var s = Buffer(len, 0.5f);
        var lp = new OnePole(); float brown = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            float f0 = 46f;
            float tone = 0.55f * Mathf.Sin(Tau * f0 * t) + 0.3f * Mathf.Sin(Tau * f0 * 2f * t + 0.4f)
                       + 0.14f * Mathf.Sin(Tau * f0 * 3f * t + 1.1f) + 0.07f * Mathf.Sin(Tau * f0 * 5f * t + 2.2f);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Tau * 1.5f * t);   // pump cycle
            brown = (brown + 0.02f * (float)(rnd.NextDouble() * 2 - 1)) / 1.02f;
            float rumble = lp.Low(brown * 8f, 160f, sr);
            s[i] = tone * pulse * 0.8f + rumble * 0.5f;
        }
        s = MakeSeamless(s, len, 0.5f); Normalise(s, 0.8f);
        return Clip("Sub Engine Hum", s);
    }

    /// <summary>Background machinery: a soft pump knock, a ventilation whirr and faint relay ticks.</summary>
    public static AudioClip Machinery(int seed = 2)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 6f;
        var s = Buffer(len, 0.5f);
        var bp = new Svf(); var lp = new OnePole();
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            float white = (float)(rnd.NextDouble() * 2 - 1);
            float whirr = bp.Band(white, 240f + 8f * Mathf.Sin(Tau * 0.5f * t), 6f, sr) * 0.35f;
            float phase = (t * 0.75f) % 1f;                           // pump knock every 1.33 s
            float knock = Mathf.Exp(-phase * 30f) * Mathf.Sin(Tau * 70f * phase) * 0.6f;
            s[i] = lp.Low(whirr + knock, 1800f, sr);
        }
        // faint relay ticks
        for (int k = 0; k < 7; k++)
        {
            int at = rnd.Next(0, Mathf.RoundToInt(len * sr) - sr / 10);
            for (int j = 0; j < sr / 60; j++) s[at + j] += 0.25f * Mathf.Exp(-j / (sr * 0.002f)) * Mathf.Sin(Tau * 2300f * j / sr);
        }
        s = MakeSeamless(s, len, 0.5f); Normalise(s, 0.7f);
        return Clip("Sub Machinery", s);
    }

    /// <summary>Water rushing past the hull (shaped noise; the speed changes its filter and volume at runtime).</summary>
    public static AudioClip WaterFlow(int seed = 3)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 5f;
        var s = Buffer(len, 0.6f);
        var lp = new OnePole(); var bp = new Svf(); float brown = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            float white = (float)(rnd.NextDouble() * 2 - 1);
            brown = (brown + 0.03f * white) / 1.03f;
            float swirl = 0.7f + 0.3f * Mathf.PerlinNoise(t * 1.7f, 0.3f);
            float gurgle = bp.Band(white, 350f + 200f * Mathf.PerlinNoise(t * 3f, 5f), 3f, sr) * 0.25f;
            s[i] = lp.Low(brown * 6f, 900f, sr) * swirl + gurgle;
        }
        s = MakeSeamless(s, len, 0.6f); Normalise(s, 0.8f);
        return Clip("Sub Water Flow", s);
    }

    /// <summary>Quiet instruments: 120 Hz transformer hum, a faint high whine and soft status blips.</summary>
    public static AudioClip Electronics(int seed = 4)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 8f;
        var s = Buffer(len, 0.3f);
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            s[i] = 0.25f * Mathf.Sin(Tau * 120f * t) + 0.08f * Mathf.Sin(Tau * 240f * t) + 0.015f * Mathf.Sin(Tau * 4700f * t);
        }
        for (int k = 0; k < 5; k++)
        {
            int at = rnd.Next(0, Mathf.RoundToInt((len - 0.3f) * sr));
            float f = rnd.NextDouble() < 0.5 ? 1320f : 1760f;
            int n = sr / 14;
            for (int j = 0; j < n; j++) s[at + j] += 0.18f * Mathf.Sin(Mathf.PI * j / n) * Mathf.Sin(Tau * f * j / sr);
        }
        s = MakeSeamless(s, len, 0.3f); Normalise(s, 0.6f);
        return Clip("Sub Electronics", s);
    }

    /// <summary>Propeller wash: noise chopped at the blade rate plus a low tone (pitch follows speed at runtime).</summary>
    public static AudioClip Propeller(int seed = 5)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 4f;
        var s = Buffer(len, 0.4f);
        var lp = new OnePole(); var lp2 = new OnePole();
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            float white = (float)(rnd.NextDouble() * 2 - 1);
            float chop = 0.55f + 0.45f * Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * 9f * t)), 3f);   // 18 blade passes per second
            float wash = lp.Low(white, 700f, sr) * chop;
            float tone = 0.35f * Mathf.Sin(Tau * 72f * t) + 0.15f * Mathf.Sin(Tau * 144f * t);
            s[i] = lp2.Low(wash * 1.6f + tone, 1400f, sr);
        }
        s = MakeSeamless(s, len, 0.4f); Normalise(s, 0.8f);
        return Clip("Sub Propeller", s);
    }

    /// <summary>Hydraulic steering servo: a muffled whine with some flow noise.</summary>
    public static AudioClip Servo(int seed = 6)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 3f;
        var s = Buffer(len, 0.3f);
        var lp = new OnePole(); var bp = new Svf();
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            float saw = 0f;
            for (int h = 1; h <= 6; h++) saw += Mathf.Sin(Tau * 180f * h * t) / h;
            float hiss = bp.Band((float)(rnd.NextDouble() * 2 - 1), 900f, 2f, sr) * 0.4f;
            s[i] = lp.Low(saw * 0.35f + hiss, 1200f, sr) * (0.9f + 0.1f * Mathf.Sin(Tau * 6f * t));
        }
        s = MakeSeamless(s, len, 0.3f); Normalise(s, 0.7f);
        return Clip("Sub Servo", s);
    }

    /// <summary>The deep ocean itself: a very low, slowly swelling pressure rumble.</summary>
    public static AudioClip DeepRumble(int seed = 7)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 10f;
        var s = Buffer(len, 1.5f);
        var lp = new OnePole(); var lp2 = new OnePole(); float brown = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            brown = (brown + 0.02f * (float)(rnd.NextDouble() * 2 - 1)) / 1.02f;
            float swell = 0.6f + 0.4f * Mathf.Sin(Tau * 0.1f * t) * Mathf.Sin(Tau * 0.07f * t + 1f);
            s[i] = lp2.Low(lp.Low(brown * 12f, 90f, sr), 70f, sr) * swell + 0.12f * Mathf.Sin(Tau * 31f * t) * swell;
        }
        s = MakeSeamless(s, len, 1.5f); Normalise(s, 0.85f);
        return Clip("Deep Ocean Rumble", s);
    }

    /// <summary>Rough water against the hull: low rumble with fast buffeting.</summary>
    public static AudioClip TurbulenceRumble(int seed = 8)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 4f;
        var s = Buffer(len, 0.5f);
        var lp = new OnePole(); float brown = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            brown = (brown + 0.04f * (float)(rnd.NextDouble() * 2 - 1)) / 1.04f;
            float buffet = 0.5f + 0.5f * Mathf.PerlinNoise(t * 7f, 2f);
            s[i] = lp.Low(brown * 10f, 220f, sr) * buffet;
        }
        s = MakeSeamless(s, len, 0.5f); Normalise(s, 0.85f);
        return Clip("Turbulence Rumble", s);
    }

    /// <summary>Predator tension: low beating tones (two close frequencies) under a slow, uneasy swell.</summary>
    public static AudioClip TensionDrone(int seed = 9)
    {
        int sr = SR; float len = 8f;
        var s = Buffer(len, 1f);
        var rnd = new System.Random(seed);
        var lp = new OnePole(); float brown = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            brown = (brown + 0.02f * (float)(rnd.NextDouble() * 2 - 1)) / 1.02f;
            float beat = Mathf.Sin(Tau * 55f * t) + Mathf.Sin(Tau * 57.5f * t) + 0.6f * Mathf.Sin(Tau * 82.5f * t + 0.5f) + 0.35f * Mathf.Sin(Tau * 116.5f * t);
            float swell = 0.65f + 0.35f * Mathf.Sin(Tau * 0.125f * t);
            s[i] = beat * 0.3f * swell + lp.Low(brown * 6f, 120f, sr) * 0.5f;
        }
        s = MakeSeamless(s, len, 1f); Normalise(s, 0.8f);
        return Clip("Tension Drone", s);
    }

    /// <summary>Emergency alarm: a low, pulsing two-tone klaxon, one cycle (loop it).</summary>
    public static AudioClip Alarm()
    {
        int sr = SR; float len = 1.2f;
        var s = Buffer(len);
        var lp = new OnePole();
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            bool on = t < 0.85f;
            float f = t < 0.42f ? 392f : 330f;
            float sq = 0f;
            for (int h = 1; h <= 7; h += 2) sq += Mathf.Sin(Tau * f * h * t) / h;   // soft square
            float env = on ? Mathf.Clamp01(Mathf.Min(t / 0.02f, (0.85f - t) / 0.05f)) : 0f;
            s[i] = lp.Low(sq * env, 2200f, sr);
        }
        Normalise(s, 0.8f);
        return Clip("Sub Alarm", s);
    }

    // ------------------------------------------------------------------ one-shots
    /// <summary>A hull creak: a low groan sliding down in pitch, with small metal ticks.</summary>
    public static AudioClip HullCreak(int seed)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 1.4f + (float)rnd.NextDouble() * 1.4f;
        var s = Buffer(len);
        var bp = new Svf(); var bp2 = new Svf(); var lp = new OnePole();
        float f0 = 70f + (float)rnd.NextDouble() * 60f, f1 = f0 * (0.6f + (float)rnd.NextDouble() * 0.2f);
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr, k = t / len;
            float white = (float)(rnd.NextDouble() * 2 - 1);
            float stick = Mathf.PerlinNoise(t * 25f, seed) > 0.55f ? 1f : 0.3f;   // stick-slip friction
            float f = Mathf.Lerp(f0, f1, k);
            float groan = bp.Band(white * stick, f, 25f, sr) + 0.5f * bp2.Band(white * stick, f * 2.03f, 18f, sr);
            float env = Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.7f));
            s[i] = lp.Low(groan, 900f, sr) * env;
        }
        for (int k = 0; k < 3; k++)
        {
            int at = rnd.Next(0, s.Length - sr / 20);
            float f = 600f + (float)rnd.NextDouble() * 900f;
            for (int j = 0; j < sr / 25; j++) s[at + j] += 0.15f * Mathf.Exp(-j / (sr * 0.008f)) * Mathf.Sin(Tau * f * j / sr);
        }
        Fade(s, 0.05f, 0.2f); Normalise(s, 0.8f);
        return Clip("Hull Creak " + seed, s);
    }

    /// <summary>A hull impact: a deep boom, a ringing steel hull (inharmonic partials) and a burst of debris noise.</summary>
    public static AudioClip HullImpact(int seed, bool heavy)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = heavy ? 3.2f : 1.6f;
        var s = Buffer(len);
        var lp = new OnePole();
        float[] partials = { 197f, 331f, 467f, 612f, 829f, 1103f };
        float[] decays = { 1.1f, 0.8f, 0.6f, 0.45f, 0.3f, 0.2f };
        float boomPhase = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr;
            float boomF = Mathf.Lerp(38f, heavy ? 95f : 120f, Mathf.Exp(-t * 18f));
            boomPhase += Tau * boomF / sr;
            float boom = Mathf.Sin(boomPhase) * Mathf.Exp(-t * (heavy ? 2.2f : 4f)) * (heavy ? 1.2f : 0.8f);
            float ring = 0f;
            for (int p = 0; p < partials.Length; p++)
                ring += Mathf.Sin(Tau * partials[p] * (1f + 0.002f * p) * t + p) * Mathf.Exp(-t / (decays[p] * (heavy ? 1.3f : 0.8f))) / (p + 1.5f);
            float debris = (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-t * 14f) * 0.6f;
            s[i] = boom + lp.Low(ring * 0.9f + debris, heavy ? 2500f : 3500f, sr);
        }
        Fade(s, 0.001f, 0.3f); Normalise(s, 0.95f);
        return Clip(heavy ? "Hull Impact Heavy" : "Hull Impact", s);
    }

    /// <summary>Sonar contact warning: two descending pings with a long underwater echo tail.</summary>
    public static AudioClip SonarWarning()
    {
        int sr = SR; float len = 2.8f;
        var s = Buffer(len);
        for (int ping = 0; ping < 2; ping++)
        {
            float start = ping * 0.55f;
            for (int i = Mathf.RoundToInt(start * sr); i < s.Length; i++)
            {
                float t = (float)i / sr - start;
                float f = Mathf.Lerp(1250f, 820f, Mathf.Clamp01(t / 0.35f));
                float env = Mathf.Min(1f, t / 0.01f) * Mathf.Exp(-t * 2.6f);
                s[i] += Mathf.Sin(Tau * f * t) * env * (ping == 0 ? 1f : 0.85f);
            }
        }
        // simple echo
        int d = Mathf.RoundToInt(0.32f * sr);
        for (int i = d; i < s.Length; i++) s[i] += s[i - d] * 0.35f;
        Fade(s, 0.002f, 0.4f); Normalise(s, 0.8f);
        return Clip("Sonar Contact Warning", s);
    }

    /// <summary>A short, soft proximity beep (rock close by).</summary>
    public static AudioClip ProximityBeep()
    {
        int sr = SR; float len = 0.09f;
        var s = Buffer(len);
        for (int i = 0; i < s.Length; i++) { float t = (float)i / sr; s[i] = Mathf.Sin(Tau * 980f * t) * Mathf.Sin(Mathf.PI * t / len); }
        Normalise(s, 0.6f);
        return Clip("Proximity Beep", s);
    }

    /// <summary>A heavy, muffled double thump - felt more than heard (the megalodon's approach, like a heartbeat).</summary>
    public static AudioClip Thump()
    {
        int sr = SR; float len = 0.8f;
        var s = Buffer(len);
        for (int beat = 0; beat < 2; beat++)
        {
            float start = beat * 0.26f, amp = beat == 0 ? 1f : 0.7f;
            float phase = 0f;
            for (int i = Mathf.RoundToInt(start * sr); i < s.Length; i++)
            {
                float t = (float)i / sr - start;
                phase += Tau * Mathf.Lerp(34f, 62f, Mathf.Exp(-t * 25f)) / sr;
                s[i] += Mathf.Sin(phase) * Mathf.Exp(-t * 9f) * amp;
            }
        }
        Fade(s, 0.002f, 0.1f); Normalise(s, 0.95f);
        return Clip("Low Thump", s);
    }

    /// <summary>A burst of bubbles: quick rising 'blips'.</summary>
    public static AudioClip Bubbles(int seed)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 1.2f;
        var s = Buffer(len);
        int count = 14 + rnd.Next(10);
        for (int b = 0; b < count; b++)
        {
            int at = rnd.Next(0, s.Length - sr / 8);
            float f0 = 300f + (float)rnd.NextDouble() * 700f, dur = 0.03f + (float)rnd.NextDouble() * 0.05f;
            int n = Mathf.RoundToInt(dur * sr);
            float ph = 0f;
            for (int j = 0; j < n && at + j < s.Length; j++)
            {
                float k = (float)j / n;
                ph += Tau * f0 * (1f + k * 0.8f) / sr;
                s[at + j] += Mathf.Sin(ph) * Mathf.Exp(-k * 4f) * 0.5f;
            }
        }
        Normalise(s, 0.6f);
        return Clip("Bubbles " + seed, s);
    }

    /// <summary>A distant, deep animal call: a slow, wavering moan (whale-like), very muffled.</summary>
    public static AudioClip DistantCall(int seed)
    {
        var rnd = new System.Random(seed);
        int sr = SR; float len = 3f + (float)rnd.NextDouble() * 2.5f;
        var s = Buffer(len);
        var lp = new OnePole();
        float f0 = 90f + (float)rnd.NextDouble() * 70f, f1 = f0 * (0.55f + (float)rnd.NextDouble() * 0.6f);
        float ph = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / sr, k = t / len;
            float f = Mathf.Lerp(f0, f1, Mathf.SmoothStep(0f, 1f, k)) * (1f + 0.02f * Mathf.Sin(Tau * 4.5f * t));
            ph += Tau * f / sr;
            float voice = Mathf.Sin(ph) + 0.4f * Mathf.Sin(ph * 2f) + 0.2f * Mathf.Sin(ph * 3f);
            s[i] = lp.Low(voice, 600f, sr) * Mathf.Sin(Mathf.PI * k);
        }
        // long, dark echo
        int d = Mathf.RoundToInt(0.45f * sr);
        for (int i = d; i < s.Length; i++) s[i] += s[i - d] * 0.4f;
        Fade(s, 0.3f, 0.5f); Normalise(s, 0.7f);
        return Clip("Distant Call " + seed, s);
    }
}
