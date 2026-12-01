// UNDERWATER LIGHT (URP full-screen pass, VR single-pass ready)
// The "sunlit shallow ocean" look (inspired by the techniques of the MIT-licensed WebGPU demo "Abyssal Garden",
// written fresh for Unity URP):
//
//   1. CAUSTICS – the bright, moving net of light that a wavy surface focuses onto the seabed, rocks and hull.
//      Projected from the sun through the water surface, with a slight colour split (chromatic) like real caustics.
//   2. GOD RAYS – shafts of sunlight hanging in the water, made by ray-marching through the water in front of
//      the camera; the shafts are the same caustic pattern seen from the side, so they flicker with the waves.
//
// Both fade out with depth (the sun is gone below ~200 m) and are only on while the camera is underwater.
// Used by a "Full Screen Pass Renderer Feature" on the URP renderer (injection: Before Rendering Post Processing,
// requirements: Depth). All values are set every frame by UnderwaterLightController.cs.
Shader "DeepOcean/URP Underwater Light"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "UnderwaterLight"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            // ---- set by UnderwaterLightController.cs (global) ----
            float  _UW_Underwater;        // 0 above water, 1 under (smooth)
            float  _UW_SurfaceY;          // world Y of the sea surface
            float3 _UW_SunDir;            // direction TOWARDS the sun (normalised)
            float3 _UW_SunColor;          // sun colour x intensity
            float3 _UW_WaterColor;        // current water colour (tints the rays)
            float  _UW_Time;
            float  _UW_CausticStrength;   // brightness of caustics on surfaces
            float  _UW_CausticScale;      // metres per caustic cell
            float  _UW_CausticFadeDepth;  // caustics fade over this many metres below the surface
            float  _UW_RayStrength;       // brightness of the god rays
            float  _UW_RayLength;         // how far (m) the rays are marched in front of the camera
            float  _UW_RayFadeDepth;      // rays fade over this many metres below the surface
            float  _UW_Chromatic;         // colour split of the caustics

            // ---------------- caustic pattern ----------------
            // A warped sine lattice: produces the thin, bright, constantly moving lines of real caustics.
            float CausticLayer(float2 p, float t)
            {
                float2 w = p + 0.55 * float2(sin(p.y * 1.27 + t), cos(p.x * 1.13 - t * 0.87));
                w += 0.35 * float2(sin(w.y * 2.31 - t * 1.31), cos(w.x * 1.97 + t * 1.07));
                float v = sin(w.x * 2.0) * sin(w.y * 2.0);
                return pow(saturate(1.0 - abs(v)), 7.0);
            }

            float Caustic(float2 p, float t)
            {
                return CausticLayer(p, t) * 0.65 + CausticLayer(p * 1.73 + 4.1, t * 1.21) * 0.45;
            }

            // Where does sunlight hitting point P come through the surface? (projected along the sun direction)
            float2 SurfacePoint(float3 p)
            {
                float up = max(_UW_SunDir.y, 0.15);
                float toSurface = max(_UW_SurfaceY - p.y, 0.0);
                return (p.xz + _UW_SunDir.xz / up * toSurface) / max(_UW_CausticScale, 0.05);
            }

            // Cheap per-pixel noise to hide ray-march banding.
            float IGN(float2 pixel) { return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))); }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half3 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                if (_UW_Underwater <= 0.001) return half4(col, 1);

                float raw = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool sky = raw <= 0.000001;
                    float farRaw = 0.0001;
                #else
                    bool sky = raw >= 0.999999;
                    float farRaw = 0.9999;
                #endif
                float3 camPos = GetCameraPositionWS();
                float3 worldPos = ComputeWorldSpacePosition(uv, sky ? farRaw : raw, UNITY_MATRIX_I_VP);
                float3 toPix = worldPos - camPos;
                float sceneDist = sky ? 1e5 : length(toPix);
                float3 viewDir = toPix / max(length(toPix), 0.0001);
                float t = _UW_Time;

                // ================= 1. CAUSTICS on surfaces =================
                if (!sky && worldPos.y < _UW_SurfaceY)
                {
                    float depthBelow = _UW_SurfaceY - worldPos.y;
                    float fade = exp(-depthBelow / max(_UW_CausticFadeDepth, 0.1));
                    // Facing the light? (normal from the depth buffer)
                    float3 n = normalize(cross(ddy(worldPos), ddx(worldPos)));
                    if (dot(n, -viewDir) < 0) n = -n;
                    float facing = saturate(dot(n, _UW_SunDir) * 1.3);
                    // Far away the pattern would only shimmer: fade it with distance.
                    float distFade = saturate(1.0 - sceneDist / 120.0);

                    float2 sp = SurfacePoint(worldPos);
                    float ca = _UW_Chromatic;
                    float3 c = float3(Caustic(sp + float2(ca, 0), t), Caustic(sp, t), Caustic(sp - float2(ca, 0), t));
                    float k = _UW_CausticStrength * fade * facing * distFade * _UW_Underwater;
                    col += col * c * k * _UW_SunColor;   // brightens what is already lit, like real light
                }

                // ================= 2. GOD RAYS in the water =================
                float camBelow = _UW_SurfaceY - camPos.y;
                float rayFade = exp(-max(camBelow, 0.0) / max(_UW_RayFadeDepth, 0.1));
                if (_UW_RayStrength > 0.0 && rayFade > 0.01)
                {
                    const int STEPS = 16;
                    float marchLen = min(sceneDist, _UW_RayLength);
                    float stepLen = marchLen / STEPS;
                    float jitter = IGN(uv * _ScreenParams.xy);
                    float shafts = 0.0;
                    for (int s = 0; s < STEPS; s++)
                    {
                        float d = (s + jitter) * stepLen;
                        float3 p = camPos + viewDir * d;
                        if (p.y > _UW_SurfaceY) break;
                        // Big, soft version of the caustic pattern = the shafts' cross-section.
                        float shaft = Caustic(SurfacePoint(p) * 0.35, t * 0.6);
                        float depthFade = exp(-(_UW_SurfaceY - p.y) / max(_UW_RayFadeDepth, 0.1));
                        shafts += shaft * depthFade * exp(-d * 0.035);
                    }
                    shafts *= stepLen / max(_UW_RayLength, 0.01);
                    // Brighter when looking towards the sun (forward scattering in water).
                    float g = 0.55;
                    float cosT = dot(viewDir, _UW_SunDir);
                    float phase = (1.0 - g * g) / pow(abs(1.0 + g * g - 2.0 * g * cosT), 1.5) * 0.25;
                    float3 rayCol = lerp(_UW_SunColor, _UW_SunColor * _UW_WaterColor * 3.0, 0.5);
                    col += rayCol * shafts * phase * _UW_RayStrength * _UW_Underwater;
                }

                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
