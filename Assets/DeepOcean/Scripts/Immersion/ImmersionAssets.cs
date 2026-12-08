using UnityEngine;

/// <summary>
/// Makes the small textures and URP particle materials the immersion effects need, without any image files.
/// The setup tool (Tools > Deep Ocean > Submarine Immersion) saves them as assets so they are included in builds;
/// at runtime in the editor they are made on the fly if a material slot is empty.
/// </summary>
public static class ImmersionAssets
{
    public const string ParticleShaderName = "Universal Render Pipeline/Particles/Unlit";

    /// <summary>A soft round dot (white, alpha falls off smoothly).</summary>
    public static Texture2D MakeSoftDot(int size = 64)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Immersion Soft Dot", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(true);
        return tex;
    }

    /// <summary>A bubble: clear middle, bright rim, small highlight.</summary>
    public static Texture2D MakeBubble(int size = 64)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Immersion Bubble", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - c) / c, dy = (y - c) / c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float rim = Mathf.Exp(-Mathf.Pow((d - 0.82f) / 0.1f, 2f));
                float body = d < 0.9f ? 0.12f : 0f;
                float hx = dx + 0.35f, hy = dy - 0.35f;
                float highlight = Mathf.Exp(-(hx * hx + hy * hy) / 0.012f);
                float a = Mathf.Clamp01(rim + body + highlight) * Mathf.Clamp01((1f - d) * 8f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(true);
        return tex;
    }

    /// <summary>
    /// Sets a URP "Particles/Unlit" material up for transparent particles with camera fading (particles closer than
    /// nearFade to the eye are invisible, so the cockpit stays clear), the way the material Inspector would.
    /// </summary>
    public static void SetUpParticleMaterial(Material m, Texture tex, bool additive, float nearFade, float farFade)
    {
        if (m == null) return;
        if (tex != null) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);                       // transparent
        m.SetFloat("_Blend", additive ? 2f : 0f);         // 2 = additive, 0 = alpha
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 2f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.DisableKeyword("_ALPHAMODULATE_ON");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        // Camera fading: invisible within nearFade of the eye, fully visible from farFade.
        farFade = Mathf.Max(farFade, nearFade + 0.05f);
        m.SetFloat("_CameraFadingEnabled", 1f);
        m.SetFloat("_CameraNearFadeDistance", nearFade);
        m.SetFloat("_CameraFarFadeDistance", farFade);
        m.SetVector("_CameraFadeParams", new Vector4(nearFade, 1f / (farFade - nearFade), 0f, 0f));
        m.EnableKeyword("_FADING_ON");
        m.SetFloat("_SoftParticlesEnabled", 0f);
        m.DisableKeyword("_SOFTPARTICLES_ON");
    }

    public static Material MakeParticleMaterial(string name, Texture tex, bool additive, float nearFade, float farFade)
    {
        Shader s = Shader.Find(ParticleShaderName);
        if (s == null) s = Shader.Find("Particles/Standard Unlit");
        if (s == null) return null;
        var m = new Material(s) { name = name };
        SetUpParticleMaterial(m, tex, additive, nearFade, farFade);
        return m;
    }

    /// <summary>How much daylight is left at a real depth (1 at the surface, ~0.1 at 200 m, ~0 below 1,000 m).</summary>
    public static float Daylight(float realDepth) => Mathf.Exp(-Mathf.Max(0f, realDepth) / 90f);
}
