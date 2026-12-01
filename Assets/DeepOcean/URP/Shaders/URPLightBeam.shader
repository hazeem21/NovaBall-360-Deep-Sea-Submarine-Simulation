// HEADLIGHT BEAM (URP, VR-ready)
// A soft glowing cone in front of each submarine headlight, like a torch beam in murky water.
// URP has no volumetric light, so this fakes it: brightest near the lamp, fading along the beam,
// soft at the edges, fading out where it touches the seabed (no hard lines), and dimmed by the underwater fog.
// Needs "Depth Texture" on the URP Asset. Created and switched on/off by HeadlightBeams.cs.
Shader "DeepOcean/URP Light Beam"
{
    Properties
    {
        _BeamColor ("Beam Colour", Color) = (0.75, 0.88, 1, 1)
        _Intensity ("Intensity", Range(0, 2)) = 0.25
        _EdgeSoftness ("Edge Softness", Range(0.5, 6)) = 2.5
        _SoftContact ("Soft Contact With Seabed (m)", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Beam"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                float _Intensity, _EdgeSoftness, _SoftContact;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;   // y = 0 at the lamp, 1 at the end of the beam
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float4 screenPos  : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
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
                o.uv = input.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                // Soft edges: strongest where we look "through" the middle of the cone.
                // (also visible from INSIDE the beam, e.g. from the cockpit looking along it)
                float facing = lerp(0.4, 1.0, pow(abs(dot(normalize(i.normalWS), viewDir)), _EdgeSoftness));
                // Fade along the beam (bright at the lamp, gone at the end).
                float along = pow(saturate(1.0 - i.uv.y), 1.6);

                // Soft contact: fade where the beam passes into the seabed / rocks.
                float2 uv = i.screenPos.xy / i.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float beamEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float contact = saturate((sceneEye - beamEye) / max(_SoftContact, 0.01));

                half3 col = _BeamColor.rgb * _Intensity * facing * along * contact;
                col = MixFogColor(col, half3(0, 0, 0), i.fogFactor);   // the fog swallows the far end of the beam
                return half4(col, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
