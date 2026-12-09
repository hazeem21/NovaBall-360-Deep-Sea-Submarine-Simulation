// CRACKS IN THE SUBMARINE'S GLASS (URP, VR-ready). Drawn on a copy of the window by GlassCracks.cs.
// No texture: every crack is a star of jagged lines around an impact point, with branches and broken rings.
// The lines are laid out by the direction from the pilot's eye, but drawn ON the glass, so in VR they sit at the glass.
Shader "DeepOcean/Submarine Glass Cracks"
{
    Properties
    {
        _LineColor ("Crack Colour", Color) = (0.82, 0.93, 1, 1)
        _LineWidth ("Crack Width", Range(0.0005, 0.01)) = 0.0022
        _Opacity ("Opacity", Range(0, 1)) = 0.85
        _Shards ("Broken Glass Tint", Range(0, 0.3)) = 0.015
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Cracks"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZTest LEqual
            ZWrite Off
            Offset -1, -1
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LineColor;
                float _LineWidth, _Opacity, _Shards;
            CBUFFER_END
            // Set by GlassCracks.cs
            float4 _CrackDir[8];    // xyz = direction from the eye, w = full size (radians)
            float4 _CrackData[8];   // x = how far it has grown (0-1), y = random seed
            float4 _CrackEye;       // the pilot's eye, in the glass's own space
            float _CrackCount;

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 fromEye : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.fromEye = v.positionOS.xyz - _CrackEye.xyz;
                return o;
            }

            float h1(float a, float b) { float3 p = frac(float3(a, b, a + b) * float3(.1031, .1130, .0973)); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }

            // How far a crack line strays sideways, x along it: straight pieces with sharp corners.
            float stray(float x, float id)
            {
                float a = x * 11.0 + id, b = x * 45.0;
                float n1 = lerp(h1(floor(a), id), h1(floor(a) + 1, id), frac(a)) - .5;
                float n2 = lerp(h1(floor(b), id + 7.7), h1(floor(b) + 1, id + 7.7), frac(b)) - .5;
                return (n1 * .034 + n2 * .0035) * saturate(x * 9.0);
            }

            #define SPOKES 13
            float spokeAngle(float k, float seed) { return (k + .95 * (h1(k, seed) - .5)) * (6.2831853 / SPOKES); }
            float2 onSpoke(float k, float seed, float x)
            {
                float a = spokeAngle(k, seed), y = stray(x, seed + k * 3.1);
                float2 d = float2(cos(a), sin(a));
                return d * x + float2(-d.y, d.x) * y;
            }
            float segment(float2 p, float2 a, float2 b) { float2 ab = b - a, ap = p - a; return length(ap - ab * saturate(dot(ap, ab) / max(dot(ab, ab), 1e-8))); }
            float wrap(float k) { return k - SPOKES * floor(k / SPOKES); }

            // x = line brightness, y = dark edge next to the lines, z = tint of the broken pieces
            float3 crack(float2 q, float size, float grown, float seed, float pix)
            {
                float r = length(q);
                float k0 = floor(atan2(q.y, q.x) / (6.2831853 / SPOKES) + SPOKES);
                float lines = 0, dark = 0;
                [unroll] for (int i = -1; i <= 2; i++)
                {
                    float k = wrap(k0 + i);
                    float a = spokeAngle(k, seed);
                    float2 d = float2(cos(a), sin(a));
                    float x = dot(q, d), y = dot(q, float2(-d.y, d.x));
                    float len = size * (.22 + .78 * h1(k, seed + 5.0) * h1(k, seed + 6.0) * 1.3) * grown;
                    if (x <= 0 || x > len) continue;
                    float thin = 1.0 - .8 * x / max(len, 1e-4);
                    float s = stray(x, seed + k * 3.1);
                    float dist = abs(y - s);
                    // a branch that splits off part of the way
                    float x0 = size * (.12 + .3 * h1(k, seed + 9.0)), slope = (h1(k, seed + 11.0) > .5 ? 1 : -1) * (.22 + .35 * h1(k, seed + 13.0));
                    if (x > x0 && x < x0 + size * .3) dist = min(dist, abs(y - s - (x - x0) * slope - stray(x - x0, seed + k * 5.3)) * .85 + (1 - saturate((x0 + size * .3 - x) * 40)) * .01);
                    float w = _LineWidth * thin; float glint = .45 + .55 * h1(floor(x * 38.0), seed + k);   // pieces of the crack catch the light differently
                    lines = max(lines, glint * (1 - smoothstep(w * .5, w * .5 + pix, dist)) * saturate(w / pix + .25));
                    dark = max(dark, (1 - smoothstep(w * .5, w * 2.5 + pix, dist)) * thin);
                }
                // broken rings: straight pieces from one crack to the next
                float cell = 0;
                [unroll] for (int j = 0; j < 4; j++)
                {
                    float ring = size * (.07 + .11 * j + .02 * j * j);
                    [unroll] for (int m = -1; m <= 1; m++)
                    {
                        float ka = wrap(k0 + m), kb = wrap(k0 + m + 1);
                        float ra = ring * (.75 + .5 * h1(ka, seed + 20 + j)), rb = ring * (.75 + .5 * h1(kb, seed + 20 + j));
                        if (h1(ka, seed + 40 + j) < .12 + .17 * j || max(ra, rb) > size * .45 * grown) continue;
                        float dist = segment(q, onSpoke(ka, seed, ra), onSpoke(kb, seed, rb)), w = _LineWidth * .6;
                        lines = max(lines, (.35 + .45 * h1(ka, seed + 70 + j)) * (1 - smoothstep(w * .5, w * .5 + pix, dist)) * saturate(w / pix + .25));
                        dark = max(dark, .6 * (1 - smoothstep(w * .5, w * 2.5 + pix, dist)));
                    }
                    cell += step(ring * .85, r);
                }
                // crushed white glass at the middle, and pieces that catch the light differently
                float crushed = (1 - smoothstep(0, size * .05, r * (.7 + .6 * h1(floor(q.x * 500), floor(q.y * 500) + seed)))) * saturate(grown * 4);
                float shard = h1(k0 + cell * 17, seed + 60) * step(.55, h1(k0 + cell * 5, seed + 61)) * step(r, size * .34 * min(grown, 1)) * saturate(1.2 - r / (size * .34));
                return float3(max(lines, crushed * .7), dark, shard);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 v = normalize(i.fromEye);
                float pix = max(length(fwidth(v)) * .8, 1e-5);
                float lines = 0, dark = 0, shard = 0;
                [loop] for (int n = 0; n < (int)_CrackCount; n++)
                {
                    float3 c = _CrackDir[n].xyz;
                    float size = _CrackDir[n].w, facing = dot(v, c);
                    if (facing < .5 || _CrackData[n].x <= 0) continue;
                    float3 side = normalize(cross(float3(0, 1, 0), c)), up = cross(c, side);
                    float2 q = float2(dot(v, side), dot(v, up)) / facing;
                    if (dot(q, q) > size * size * 1.3) continue;
                    float3 k = crack(q, size, _CrackData[n].x, _CrackData[n].y, pix);
                    lines = max(lines, k.x); dark = max(dark, k.y); shard = max(shard, k.z);
                }
                float light = lines * _Opacity;
                float tint = shard * _Shards * (1 - light);
                float shadow = dark * .45 * _Opacity * (1 - light);
                return half4(_LineColor.rgb * (light + tint), saturate(light + tint + shadow));   // premultiplied
            }
            ENDHLSL
        }
    }
    FallBack Off
}
