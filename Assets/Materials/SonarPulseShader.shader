Shader "Custom/URPSonarPulse"
{
    Properties
    {
        _PulseColor ("Sonar Color", Color) = (0.0, 1.0, 0.65, 1.0)
        _RimPower ("Edge Sharpness", Range(1.0, 10.0)) = 4.0
        _Alpha ("Opacity", Range(0.0, 1.0)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _PulseColor;
                float _RimPower;
                float _Alpha;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.viewDirWS = normalize(_WorldSpaceCameraPos - posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float ndotv = abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                float fresnel = pow(1.0 - ndotv, _RimPower);
                return half4(_PulseColor.rgb, fresnel * _Alpha);
            }
            ENDHLSL
        }
    }
}