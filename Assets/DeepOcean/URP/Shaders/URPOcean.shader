// URP OCEAN SHADER (Deep Ocean project)
// An HDRP-style ocean for the Universal Render Pipeline:
//   - 4 Gerstner waves move the surface (same wave maths as HDRP's ocean swell)
//   - per-pixel wave normals + 2 small ripple waves for sparkle
//   - refraction: you see the seabed through shallow water (needs "Opaque Texture" on the URP Asset)
//   - depth colour: turquoise when shallow, deep blue when deep (needs "Depth Texture" on the URP Asset)
//   - sky reflection (Fresnel) + sun glint
//   - foam on the wave crests
//   - UNDERSIDE: seen from below it shows a bright "Snell's window" overhead and dark water at an angle
//   - works with URP fog (used as the underwater fog) and with single-pass VR (Meta Quest)
//
// The wave settings are written every frame by URPOcean.cs, so C# (camera under/above water)
// and the shader always agree on the wave height.
Shader "DeepOcean/URP Ocean"
{
    Properties
    {
        [Header(Colours)]
        _ShallowColor ("Shallow Colour (only in the first metres)", Color) = (0.20, 0.62, 0.62, 1)
        _DeepColor ("Deep Colour (open ocean)", Color) = (0.02, 0.11, 0.20, 1)
        _DepthMaxDistance ("Depth For Full Deep Colour (m)", Float) = 8
        _ScatterColor ("Wave Crest Glow Colour", Color) = (0.10, 0.55, 0.50, 1)
        _ScatterStrength ("Wave Crest Glow Strength", Range(0, 3)) = 1
        _UnderwaterColor ("Underwater Colour (set by script)", Color) = (0.10, 0.42, 0.62, 1)

        [Header(Surface)]
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _ReflectionStrength ("Sky Reflection Strength", Range(0, 2)) = 1
        _ReflectionBoost ("Extra Reflection (also looking down)", Range(0, 0.6)) = 0.1
        _SunGlint ("Sun Glint", Range(0, 10)) = 3
        _RefractionStrength ("Refraction Strength", Range(0, 0.2)) = 0.04

        [Header(Ripples)]
        _RippleStrength ("Ripple Strength", Range(0, 1)) = 0.35
        _RippleScale ("Ripple Wavelength (m)", Float) = 3

        [Header(Sky fallback used when URP has no reflection yet)]
        _SkyColor ("Sky Colour (zenith)", Color) = (0.35, 0.58, 0.85, 1)
        _HorizonColor ("Sky Colour (horizon)", Color) = (0.75, 0.85, 0.93, 1)

        [Header(Foam)]
        _FoamColor ("Foam Colour", Color) = (0.9, 0.95, 1, 1)
        _FoamAmount ("Foam Amount (only the highest crests)", Range(0, 1)) = 0.15
        _WaveMaxHeight ("Max Wave Height (set by script)", Float) = 1

        [Header(Waves set by URPOcean.cs)]
        _WaveA ("Wave A (dirX, dirZ, steepness, wavelength)", Vector) = (1, 0, 0.20, 60)
        _WaveB ("Wave B", Vector) = (0, 1, 0.18, 31)
        _WaveC ("Wave C", Vector) = (1, 1, 0.12, 18)
        _WaveD ("Wave D", Vector) = (-0.6, 0.8, 0.08, 11)
        _OceanTime ("Ocean Time (set by script)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "OceanForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off        // draw both the top and the underside
            ZWrite On
            Blend Off       // we composite the refraction ourselves, so the result is opaque

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _UnderwaterColor, _FoamColor, _SkyColor, _HorizonColor, _ScatterColor;
                float _DepthMaxDistance, _Smoothness, _ReflectionStrength, _ReflectionBoost, _SunGlint, _RefractionStrength, _ScatterStrength;
                float _RippleStrength, _RippleScale, _FoamAmount, _WaveMaxHeight;
                float4 _WaveA, _WaveB, _WaveC, _WaveD;
                float _OceanTime;
            CBUFFER_END

            // "Dry zone" inside the submarine hull, set by OceanCabinMask.cs (global, shared by all ocean materials).
            // No water is drawn inside this ellipsoid, so the sea never appears inside the cockpit.
            float4x4 _OceanCabinWorldToLocal;
            float4 _OceanCabinHalfSize;
            float _OceanCabinEnabled;

            // "Dry rooms" inside buildings (e.g. the ManaOne research centre), set by OceanDryZones.cs.
            // Each matrix maps world space onto the cube -1..1 of one room; no water is drawn inside.
            #define OCEAN_MAX_DRY_BOXES 32
            float4x4 _OceanDryBoxes[OCEAN_MAX_DRY_BOXES];
            int _OceanDryBoxCount;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 baseXZ     : TEXCOORD1;   // undisplaced world XZ, for per-pixel normals
                float  crest      : TEXCOORD2;   // wave height, for foam
                float4 screenPos  : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // One Gerstner wave. wave = (dirX, dirZ, steepness, wavelength).
            float3 Gerstner(float4 wave, float2 p, inout float3 tangent, inout float3 binormal)
            {
                float steepness = wave.z;
                float k = 2.0 * PI / max(wave.w, 0.01);
                float c = sqrt(9.8 / k);
                float2 d = normalize(wave.xy + 1e-5);
                float f = k * (dot(d, p) - c * _OceanTime);
                float a = steepness / k;
                float s = sin(f), co = cos(f);
                tangent  += float3(-d.x * d.x * steepness * s, d.x * steepness * co, -d.x * d.y * steepness * s);
                binormal += float3(-d.x * d.y * steepness * s, d.y * steepness * co, -d.y * d.y * steepness * s);
                return float3(d.x * a * co, a * s, d.y * a * co);
            }

            float3 Waves(float2 p, out float3 normal)
            {
                float3 t = float3(1, 0, 0), b = float3(0, 0, 1);
                float3 offset = Gerstner(_WaveA, p, t, b) + Gerstner(_WaveB, p, t, b)
                              + Gerstner(_WaveC, p, t, b) + Gerstner(_WaveD, p, t, b);
                normal = normalize(cross(b, t));
                return offset;
            }

            // Sky reflection. If URP has not generated an environment reflection yet (it comes back black),
            // use a simple sky gradient instead so the water never looks like dark plastic.
            half3 SkyReflection(float3 dir, float roughness)
            {
                half3 probe = GlossyEnvironmentReflection(dir, roughness, 1.0);
                half3 gradient = lerp(_HorizonColor.rgb, _SkyColor.rgb, saturate(dir.y * 2.0));
                float probeLum = dot(probe, half3(0.299, 0.587, 0.114));
                return lerp(gradient, probe, saturate(probeLum * 20.0));
            }

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 ws = TransformObjectToWorld(input.positionOS.xyz);
                float3 n;
                float3 offset = Waves(ws.xz, n);
                o.baseXZ = ws.xz;
                ws += offset;
                o.crest = offset.y;
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // ---- keep the inside of the submarine dry ----
                if (_OceanCabinEnabled > 0.5)
                {
                    float3 lp = mul(_OceanCabinWorldToLocal, float4(i.positionWS, 1.0)).xyz / max(_OceanCabinHalfSize.xyz, 0.001);
                    if (dot(lp, lp) < 1.0) discard;
                }

                // ---- keep the rooms of buildings dry ----
                int dryCount = min(_OceanDryBoxCount, OCEAN_MAX_DRY_BOXES);
                for (int d = 0; d < dryCount; d++)
                {
                    float3 bp = mul(_OceanDryBoxes[d], float4(i.positionWS, 1.0)).xyz;
                    if (all(abs(bp) < 1.0)) discard;
                }

                // ---- per-pixel normal from the big waves + small ripples ----
                float3 n;
                Waves(i.baseXZ, n);
                float3 rt = float3(1, 0, 0), rb = float3(0, 0, 1);
                float rippleT = _OceanTime * 1.7;
                float rs = _RippleStrength * 0.15;
                float rl = max(_RippleScale, 0.1);
                float4 r1 = float4( 0.8, 0.6, rs, rl);
                float4 r2 = float4(-0.5, 0.9, rs, rl * 0.63);
                Gerstner(r1, i.baseXZ * 1.0 + rippleT, rt, rb);
                Gerstner(r2, i.baseXZ * 1.3 - rippleT, rt, rb);
                float3 rippleN = normalize(cross(rb, rt));
                // Ripples fade out with distance (far away they would only flicker)
                float camDist = length(GetCameraPositionWS() - i.positionWS);
                float rippleFade = saturate(1.0 - camDist / 250.0);
                n = normalize(float3(n.x + rippleN.x * rippleFade, n.y, n.z + rippleN.z * rippleFade));

                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float2 screenUV = i.screenPos.xy / i.screenPos.w;

                Light sun = GetMainLight();
                half3 color;

                if (isFrontFace)
                {
                    // ================= ABOVE THE WATER =================
                    // Refraction: look slightly "bent" at what is under the surface.
                    float2 refrUV = screenUV + n.xz * _RefractionStrength;
                    float sceneDepth = LinearEyeDepth(SampleSceneDepth(refrUV), _ZBufferParams);
                    float surfDepth = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    if (sceneDepth < surfDepth) { refrUV = screenUV; sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams); }
                    float waterDepth = max(0, sceneDepth - surfDepth);
                    float depth01 = saturate(waterDepth / max(_DepthMaxDistance, 0.01));

                    // How much light reaches the water body: sky light (ambient) + a little direct sun.
                    half3 skyLight = SampleSH(float3(0, 1, 0));
                    half3 bodyLight = skyLight + sun.color * saturate(sun.direction.y) * 0.25;

                    // Water body: what is under the surface fades into the deep ocean colour within a few metres.
                    half3 below = SampleSceneColor(refrUV);
                    half3 deepLit = _DeepColor.rgb * bodyLight;
                    half3 shallowLit = below * _ShallowColor.rgb * 1.4;
                    half3 body = lerp(shallowLit, deepLit, depth01);

                    // Wave-crest glow: sunlight shining THROUGH the thin top of a wave (green-blue, seen against the sun).
                    float crest01 = i.crest / max(_WaveMaxHeight, 0.01);
                    float3 scatterDir = normalize(sun.direction + n * 0.6);
                    float scatter = pow(saturate(dot(viewDir, -scatterDir)), 4.0) * saturate(crest01 * 0.8 + 0.2);
                    scatter += saturate(crest01) * 0.15;   // a little glow on every crest
                    body += _ScatterColor.rgb * scatter * _ScatterStrength * sun.color * 0.5;

                    // Sky reflection with a physically based Fresnel (2% looking straight down, ~100% at the horizon).
                    float NdotV = saturate(dot(n, viewDir));
                    float fresnel = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);
                    float3 reflDir = reflect(-viewDir, n);
                    reflDir.y = abs(reflDir.y);   // never reflect "below the horizon"
                    half3 refl = SkyReflection(reflDir, 1.0 - _Smoothness);
                    color = lerp(body, refl, saturate(fresnel * _ReflectionStrength + _ReflectionBoost));

                    // Sun glint (sharp sparkles)
                    float3 h = normalize(sun.direction + viewDir);
                    float spec = pow(saturate(dot(n, h)), lerp(64, 2048, _Smoothness)) * _SunGlint;
                    color += sun.color * spec;

                    // Foam only on the very highest crests (relative to the current wave size), broken up by ripples
                    float foam = smoothstep(1.0 - _FoamAmount, 1.0, crest01);
                    foam *= saturate(0.5 + (rippleN.x + rippleN.z) * 3.0);
                    color = lerp(color, _FoamColor.rgb * (sun.color * 0.4 + 0.6), foam * 0.8);
                }
                else
                {
                    // ================= UNDER THE WATER (looking up) =================
                    float3 nUp = -n;                                  // normal facing the viewer below
                    float lookUp = saturate(dot(-viewDir, float3(0, 1, 0)));
                    // Snell's window: only a cone of ~49° shows the bright sky; outside it the surface mirrors the dark water.
                    float window = smoothstep(0.62, 0.80, lookUp + nUp.x * 0.08 + nUp.z * 0.08);
                    half3 skyThrough = SkyReflection(float3(0, 1, 0), 0.4) * 1.3 + sun.color * 0.25;
                    color = lerp(_UnderwaterColor.rgb * 0.8, skyThrough, window);
                    // The sun seen through the wavy surface
                    float3 toSun = normalize(sun.direction + nUp * 0.15);
                    float sparkle = pow(saturate(dot(-viewDir, toSun)), 256) * 3.0;
                    color += sun.color * sparkle * window;
                }

                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
