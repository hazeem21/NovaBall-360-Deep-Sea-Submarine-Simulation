// URP VOLUMETRIC CLOUDS (The Meg)
// A URP + single-pass VR port of the imported "LemonSpawn/VolumetricClouds" (Assets/VolClouds), which only works in the
// built-in render pipeline (URP never draws its "ForwardBase" pass). The cloud maths is the same:
//   - a layer of clouds between two heights (_H.x to _H.y, world metres), made from layered 3D noise
//   - ray-marched from the camera, lit by the URP main light (the sun), with a sun glare
// What is new:
//   - _CloudOffset (set by URPVolumetricClouds.cs every frame) slides the clouds along the wind, so they MOVE
//   - works with the camera below, inside or above the cloud layer
//   - _MaxSteps / _Octaves trade quality for speed (lower them for the Meta Quest)
// Draw it on a big sphere around the camera (URPVolumetricClouds.cs does that).
Shader "DeepOcean/URP Volumetric Clouds"
{
    Properties
    {
        _H ("Height (from, to) - set by script", Vector) = (500, 1500, 0, 0)
        _CloudScale ("Scale", Range(0, 1)) = 0.3
        _CloudColor ("Color", Color) = (1, 1, 1, 1)
        _CloudDistance ("Distance Fade", Range(0, 0.25)) = 0.05
        _MaxSteps ("Max Steps (quality / speed)", Range(8, 96)) = 48
        _Octaves ("Noise Detail (octaves)", Range(3, 7)) = 7
        _CloudSubtract ("Subtract (less = more clouds)", Range(0, 1)) = 0.54
        _CloudScattering ("Scattering", Range(1, 3)) = 1.5
        _CloudHeightScatter ("Height Scattering", Range(0.5, 6)) = 2
        _CloudAlpha ("Density", Range(0, 1)) = 0.56
        _CloudHardness ("Hardness", Range(0, 1)) = 1
        _CloudBrightness ("Brightness", Range(0, 2)) = 1.33
        _SunGlare ("Sun Glare", Range(0, 2)) = 0.9
        _CloudOffset ("Wind Offset (set by script)", Vector) = (0, 0, 0, 0)
        _CloudTime ("Shape Change Time (set by script)", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Clouds"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _H;
                float4 _CloudColor;
                float _CloudScale, _CloudDistance, _MaxSteps, _Octaves;
                float _CloudSubtract, _CloudScattering, _CloudHeightScatter;
                float _CloudAlpha, _CloudHardness, _CloudBrightness, _SunGlare;
                float4 _CloudOffset;
                float _CloudTime;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            // ---- the original LemonSpawn noise ----
            float hh(float n) { return frac(sin(n) * 653.52351823); }
            float noise3(float3 x)
            {
                float3 p = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                float n = p.x + p.y * 157.0 + 113.0 * p.z;
                return lerp(lerp(lerp(hh(n + 0.0), hh(n + 1.0), f.x), lerp(hh(n + 157.0), hh(n + 158.0), f.x), f.y),
                            lerp(lerp(hh(n + 113.0), hh(n + 114.0), f.x), lerp(hh(n + 270.0), hh(n + 271.0), f.x), f.y), f.z);
            }

            // Cloud density at a WORLD position (0 = clear sky).
            float getClouds(float3 worldPos)
            {
                float3 p = (worldPos + _CloudOffset.xyz) * (0.0001 * _CloudScale);   // the wind slides the pattern
                p.y *= _CloudHeightScatter;
                float A = 0, n = 0;
                int octaves = (int)_Octaves;
                [loop] for (int i = 1; i <= octaves; i++)
                {
                    float f = exp2((float)i);
                    float amp = 1.0 / (2.0 * pow((float)i, _CloudScattering));
                    float3 t = float3(0.3234, 0.0923, 0.25234) * _CloudTime * cos(i * 3.1234) * 0.003;   // slow change of shape
                    n += noise3((p + t) * f * 10.0) * amp;
                    A += amp;
                }
                return saturate(n - _CloudSubtract * A);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 cam = GetCameraPositionWS();
                float3 dir = normalize(i.positionWS - cam);
                float2 h = _H.xy;

                // Where does the view ray enter and leave the cloud layer? (camera below, inside or above it)
                float t0, t1;
                if (abs(dir.y) < 1e-4)
                {
                    if (cam.y < h.x || cam.y > h.y) discard;
                    t0 = 0; t1 = 20000;
                }
                else
                {
                    float ta = (h.x - cam.y) / dir.y, tb = (h.y - cam.y) / dir.y;
                    t0 = max(min(ta, tb), 0.0);
                    t1 = max(ta, tb);
                    if (t1 <= 0) discard;
                }
                t1 = min(t1, t0 + 20000);   // very flat rays: stop after 20 km

                // Far away clouds fade out (original "Distance").
                float fade = saturate(_CloudDistance * t0 * 0.002 - 0.2);
                if (fade >= 0.99) discard;

                Light sun = GetMainLight();
                float3 lDir = sun.direction;

                // Fewer steps for far clouds (as the original).
                int N = (int)clamp(200000.0 / max(t0, 1.0), 8.0, _MaxSteps);
                float sl = (t1 - t0) / N;
                float3 pos = cam + dir * (t0 + sl * 0.5);
                float4 sum = 0;
                [loop] for (int s = 0; s < N; s++)
                {
                    if (sum.a >= 0.99) break;
                    float intensity = getClouds(pos) * _CloudAlpha * 6.0;
                    if (intensity > 0.01)
                    {
                        float dif = saturate(intensity - getClouds(pos + 130.0 * lDir) * 2.0);   // lit side vs shadow side
                        float3 l = float3(0.65, 0.7, 0.75) * _CloudBrightness + float3(1.0, 0.6, 0.3) * dif;
                        float4 c = float4(lerp(float3(1.0, 0.94, 0.81), float3(0.251, 0.31, 0.352), saturate(intensity)), saturate(intensity));
                        c.rgb *= l;
                        c.a *= _CloudHardness;
                        c.rgb *= c.a;
                        sum += c * (1.0 - sum.a);
                    }
                    pos += dir * sl;
                }

                float4 col = float4(1, 1, 1, 1);
                col.rgb = col.rgb * (1.0 - sum.a) + sum.rgb;
                float sunDot = saturate(dot(lDir, dir));
                col.rgb += _SunGlare * float3(1.0, 0.45, 0.22) * pow(sunDot, 3.0);
                float light = saturate(lDir.y + 0.15);   // darker when the sun is low (and at night)
                col.rgb *= light * _CloudColor.rgb;
                col.a = saturate(sum.a - fade);
                return half4(col.rgb, col.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
