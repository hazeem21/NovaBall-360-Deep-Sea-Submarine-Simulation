// URP TROPICAL OCEAN SHADER (The Meg)
// A copy of "DeepOcean/URP Ocean" with a tropical look for the view from the air (the helicopter to Mana One).
// Everything else is the same as the normal ocean: the same Gerstner waves (set by URPOcean.cs, so the
// camera's above/under-water switch still matches), the same underside seen from below, VR, fog and the
// dry cockpit (OceanCabinMask).
//
// WHAT IS NEW (above the water only):
//   - Crystal-clear water: you see the seabed through the surface. "Clarity" = how many metres of water
//     the eye can look through before the seabed is lost. Red light is absorbed first, then green, like real water.
//   - Three water colours that blend smoothly with the REAL depth of the water under each point
//     (not with the viewing angle): light turquoise in the shallows -> bright aqua -> deep ocean blue.
//   - Sunlight caustics (the moving bright net of light) on the seabed in shallow water.
//   - White foam where the water gets very shallow (along a beach or a reef).
//
// Its colours have NEW names (_TurquoiseColor, _AquaColor, _DeepBlueColor), so the scripts that tint the normal
// ocean every frame (AbyssalURPMatch, URPOcean's look presets) don't overwrite them.
// Needs "Depth Texture" and "Opaque Texture" ticked on the URP Asset (Assets/Settings/PC_RPAsset: both are on).
Shader "DeepOcean/URP Tropical Ocean"
{
    Properties
    {
        [Header(Tropical water colours by real water depth)]
        _TurquoiseColor ("Shallow: Light Turquoise", Color) = (0.42, 0.93, 0.85, 1)
        _AquaColor ("Medium: Bright Aqua Blue", Color) = (0.05, 0.68, 0.86, 1)
        _DeepBlueColor ("Deep: Ocean Blue", Color) = (0.01, 0.17, 0.42, 1)
        _AquaDepth ("Depth Where It Is Aqua (m)", Float) = 8
        _DeepDepth ("Depth Where It Is Deep Blue (m)", Float) = 45
        _ColourBrightness ("Water Colour Brightness", Range(0.2, 3)) = 1.2

        [Header(See through)]
        _Clarity ("Clarity: metres you can see through", Range(1, 120)) = 28
        _Absorption ("Absorption per colour (R, G, B)", Vector) = (1.6, 0.55, 0.3, 0)
        _SeabedTint ("Seabed Tint Through The Water", Range(0, 1)) = 0.35

        [Header(Caustics on the seabed)]
        _CausticStrength ("Caustic Strength", Range(0, 3)) = 1.2
        _CausticScale ("Caustic Size (m)", Float) = 7
        _CausticSpeed ("Caustic Speed", Range(0, 3)) = 0.6
        _CausticMaxDepth ("Caustics Fade Out By (m)", Float) = 25

        [Header(Shore foam)]
        _ShoreFoamDepth ("Shore Foam Where Shallower Than (m)", Range(0, 5)) = 1.2
        _ShoreFoamStrength ("Shore Foam Strength", Range(0, 1)) = 0.7

        [Header(Kept for the normal ocean scripts not used above water)]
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
            Name "TropicalOceanForward"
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
                half4 _TurquoiseColor, _AquaColor, _DeepBlueColor;
                float _AquaDepth, _DeepDepth, _ColourBrightness, _Clarity, _SeabedTint;
                float4 _Absorption;
                float _CausticStrength, _CausticScale, _CausticSpeed, _CausticMaxDepth, _ShoreFoamDepth, _ShoreFoamStrength;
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

            // The bright moving net of sunlight on a shallow seabed. p in caustic cells; 0..1 = dark..bright lines.
            float Caustics(float2 p, float t)
            {
                // Two layers of a wobbling grid, moving different ways; where both are bright the light gathers.
                float c = 0;
                for (int layer = 0; layer < 2; layer++)
                {
                    float2 q = p * (layer == 0 ? 1.0 : 1.37) + (layer == 0 ? float2(t, t * 0.6) : float2(-t * 0.7, t));
                    q += float2(sin(q.y * 1.7 + t * 1.3), cos(q.x * 1.5 - t * 1.1)) * 0.45;   // wobble the lines
                    float2 g = abs(frac(q) - 0.5);                                         // 0 at the cell centre, 0.5 at its edge
                    float edge = 1.0 - saturate(min(0.5 - g.x, 0.5 - g.y) * 6.0);            // bright near the cell edges
                    c += edge * edge;
                }
                return saturate(c * 0.5);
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
                    float rawDepth = SampleSceneDepth(refrUV);
                    float sceneDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    float surfDepth = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    if (sceneDepth < surfDepth)
                    {
                        // something in FRONT of the water at that spot (a rock, the helicopter): don't bend there
                        refrUV = screenUV;
                        rawDepth = SampleSceneDepth(screenUV);
                        sceneDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    }
                    // Metres of water the eye looks through (longer when looking at a slant).
                    float viewPath = max(0, sceneDepth - surfDepth);
                    // The seabed point we see, and the REAL depth of the water above it (used for the colour).
                    float3 seabedWS = ComputeWorldSpacePosition(refrUV, rawDepth, UNITY_MATRIX_I_VP);
                    float waterDepth = max(0, i.positionWS.y - seabedWS.y);
                    #if UNITY_REVERSED_Z
                        bool noSeabed = rawDepth <= 0.000001;   // nothing drawn there: open ocean, bottomless
                    #else
                        bool noSeabed = rawDepth >= 0.999999;
                    #endif
                    if (noSeabed) { waterDepth = 100000; viewPath = 100000; }

                    // How much light reaches the water body: sky light (ambient) + some direct sun (tropical noon).
                    half3 skyLight = SampleSH(float3(0, 1, 0));
                    half3 bodyLight = skyLight + sun.color * saturate(sun.direction.y) * 0.6;

                    // The three colours, blended smoothly by the real depth (overlapping ramps, so no bands).
                    half3 waterColour = lerp(_TurquoiseColor.rgb, _AquaColor.rgb, smoothstep(0.0, max(_AquaDepth, 0.01), waterDepth));
                    waterColour = lerp(waterColour, _DeepBlueColor.rgb, smoothstep(_AquaDepth * 0.5, max(_DeepDepth, _AquaDepth + 0.01), waterDepth));
                    waterColour *= bodyLight * _ColourBrightness;

                    // The seabed seen through the water, with sunlight caustics on it in the shallows.
                    half3 below = SampleSceneColor(refrUV);
                    if (!noSeabed && _CausticStrength > 0)
                    {
                        float caustic = Caustics(seabedWS.xz / max(_CausticScale, 0.1), _OceanTime * _CausticSpeed);
                        float fade = saturate(1.0 - waterDepth / max(_CausticMaxDepth, 0.1)) * saturate(sun.direction.y * 2.0);
                        below += below * caustic * fade * _CausticStrength * sun.color;
                    }
                    below = lerp(below, below * _TurquoiseColor.rgb * 1.5, _SeabedTint);   // a little sea-green on the sand

                    // Light from the seabed fades with the distance it travels through water: red first, then green, blue last.
                    float3 transmit = exp(-viewPath * max(_Absorption.xyz, 0.0) / max(_Clarity, 0.01));
                    float seen = exp(-viewPath / max(_Clarity, 0.01));   // how much of the seabed still shows
                    half3 body = below * transmit + waterColour * (1.0 - seen);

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

                    // Foam where the water gets very shallow (beach, reef), broken up by the ripples and moving with the waves.
                    if (!noSeabed && _ShoreFoamDepth > 0)
                    {
                        float shore = 1.0 - smoothstep(0.0, _ShoreFoamDepth, waterDepth);
                        float pattern = saturate(0.45 + (rippleN.x - rippleN.z) * 4.0 + sin(_OceanTime * 1.5 + waterDepth * 6.0) * 0.25);
                        color = lerp(color, _FoamColor.rgb * (sun.color * 0.4 + 0.6), saturate(shore * pattern) * _ShoreFoamStrength);
                    }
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
