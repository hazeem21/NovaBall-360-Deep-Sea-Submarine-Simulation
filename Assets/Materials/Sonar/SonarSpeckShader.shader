// Particles that flash green when the sonar wave passes them. This makes the ping visible in OPEN WATER
// (where there is no seabed for it to hit): you see a sphere of sparkles sweeping outward from the sub,
// with real parallax, instead of a flat tint on the screen. Same global values as FullScreen/SonarScan.
// URP version (was HDRP).
Shader "Custom/SonarSpeck"
{
    Properties
    {
        _Size ("Glow Softness", Range(0.5, 4)) = 1.5
        _Boost ("Brightness Boost", Float) = 4
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "SonarSpeck"
            Tags { "LightMode" = "UniversalForward" }   // URP's normal pass name (HDRP used "ForwardOnly")
            Blend One One     // additive glow
            ZWrite Off
            ZTest LEqual      // hidden behind rocks
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // global values from SonarScanEffect.cs
            float4 _SonarPingOrigin;
            float4 _SonarPingParams;
            float4 _SonarPingColor;

            CBUFFER_START(UnityPerMaterial)
                float _Size;
                float _Boost;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float glow : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);   // VR: one output per eye
                // URP world positions are real world positions (HDRP's were camera-relative,
                // which is why the old version needed GetAbsolutePositionWS)
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                float glow = 0;
                if (_SonarPingOrigin.w > 0.5)
                {
                    // how close is this speck to the travelling wave front?
                    float d = distance(posWS, _SonarPingOrigin.xyz);
                    float behind = _SonarPingParams.x - d;
                    float w = _SonarPingParams.z * 1.5;
                    float front = exp(-(behind * behind) / (w * w));
                    float energy = 1.0 - saturate(_SonarPingParams.x / _SonarPingParams.y);
                    glow = front * (0.3 + 0.7 * energy) * smoothstep(3.0, 8.0, d);
                }
                OUT.glow = glow;
                return OUT;
            }

            float4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                // soft round dot from the particle's square
                float r = length(IN.uv - 0.5) * 2.0;
                float dotShape = pow(saturate(1.0 - r), _Size);
                float3 col = _SonarPingColor.rgb * _SonarPingColor.a * _Boost * IN.glow * dotShape;
                return float4(col, 0);
            }
            ENDHLSL
        }
    }
}
