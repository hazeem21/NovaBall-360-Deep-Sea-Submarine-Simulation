// SONAR WAVE (URP, VR-ready)
// The sonar ping is a SPHERE that starts outside the submarine's hull and grows to the max range, then fades.
// Nothing is drawn inside the hull (the cockpit stays clean): see insideHull.
//
// Pass 1 "SonarShell": the sphere itself – a see-through bubble with a glowing edge (outside view),
//                      and a soft glow when you are inside it (cockpit view). Hidden behind terrain.
// Pass 2 "SonarScan":  a bright ring where the sphere touches the seabed, rocks, cliffs and creatures,
//                      plus a faint fading trail behind it. Needs "Depth Texture" on the URP Asset.
// Values are set every frame by SubmarineSonar.cs.
Shader "DeepOcean/URP Sonar Scan"
{
    Properties
    {
        _ScanColor ("Scan Colour", Color) = (0.2, 1.0, 0.85, 1)
        _ScanWidth ("Ground Ring Width (m)", Float) = 2.5
        _TrailLength ("Ground Trail Length (m)", Float) = 12
        _Intensity ("Ground Ring Brightness", Range(0, 5)) = 2
        _ShellFill ("Bubble Fill", Range(0, 1)) = 0.08
        _ShellEdge ("Bubble Edge Glow", Range(0, 3)) = 1.2
        _ShellEdgeSharpness ("Bubble Edge Sharpness", Range(1, 8)) = 3
        _IgnoreRadius ("Don't light the submarine itself (m)", Float) = 3
        _SonarOrigin ("Origin (set by script)", Vector) = (0, 0, 0, 0)
        _SonarRadius ("Radius (set by script)", Float) = 0
        _SonarFade ("Fade (set by script)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ScanColor;
            float _ScanWidth, _TrailLength, _Intensity;
            float _ShellFill, _ShellEdge, _ShellEdgeSharpness, _IgnoreRadius;
            float4 _SonarOrigin;
            float _SonarRadius, _SonarFade;
        CBUFFER_END
        float4x4 _SonarHull;   // world -> hull box, set by SubmarineSonar

        bool insideHull(float3 wp)
        {
            float3 p = abs(mul(_SonarHull, float4(wp, 1)).xyz);
            return max(p.x, max(p.y, p.z)) < 0.5;
        }

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float4 screenPos  : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 normalWS   : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            o.normalWS = TransformObjectToWorldNormal(input.normalOS);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.screenPos = ComputeScreenPos(o.positionCS);
            return o;
        }
        ENDHLSL

        // ---------------- Pass 1: the sphere (bubble) ----------------
        Pass
        {
            Name "SonarShell"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off        // front faces from outside, back faces from inside
            ZTest LEqual    // hidden behind the seabed / rocks
            ZWrite Off
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragShell
            #pragma multi_compile_instancing

            half4 fragShell(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                if (insideHull(i.positionWS)) discard;
                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float facing = saturate(abs(dot(normalize(i.normalWS), viewDir)));
                // Bubble look: glowing edge where we look along the surface, faint fill in the middle.
                float edge = pow(1.0 - facing, _ShellEdgeSharpness) * _ShellEdge;
                // Inside the bubble the back faces are what we see: a slightly stronger soft glow.
                float fill = _ShellFill * (isFrontFace ? 1.0 : 1.6);
                half3 col = _ScanColor.rgb * (edge + fill) * saturate(_SonarFade);
                return half4(col, 0);
            }
            ENDHLSL
        }

        // ---------------- Pass 2: ring on the seabed / rocks / creatures ----------------
        Pass
        {
            Name "SonarScan"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front      // draw the inner side, so it covers everything inside the sphere
            ZTest Always    // the ring sits ON the geometry, so never hide it
            ZWrite Off
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragScan
            #pragma multi_compile_instancing

            half4 fragScan(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.screenPos.xy / i.screenPos.w;
                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    if (rawDepth <= 0.000001) return 0;   // open water: nothing to light up
                #else
                    if (rawDepth >= 0.999999) return 0;
                #endif

                float3 worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float d = distance(worldPos, _SonarOrigin.xyz);
                if (d < _IgnoreRadius || insideHull(worldPos)) return 0;          // the submarine's own hull / cockpit

                float ring = 1.0 - saturate(abs(d - _SonarRadius) / max(_ScanWidth, 0.01));
                ring *= ring;
                float behind = _SonarRadius - d;
                float trail = (behind > 0) ? saturate(1.0 - behind / max(_TrailLength, 0.01)) * 0.25 : 0;

                half3 glow = _ScanColor.rgb * (ring + trail) * _Intensity * saturate(_SonarFade);
                return half4(glow, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
