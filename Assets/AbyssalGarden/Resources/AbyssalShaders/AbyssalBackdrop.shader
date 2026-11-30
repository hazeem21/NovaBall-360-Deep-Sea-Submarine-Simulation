// Fullscreen background drawn before everything else: the water in-scattering for each view direction, so the
// distance fades to the right colour at every depth (bright cyan near the surface, black in the deep, and the
// faint blue glow far overhead when you look up the Blue Hole from the abyss).
Shader "Abyssal/Backdrop"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "AbyssalCommon.cginc"
            struct v2f { float4 pos : SV_POSITION; float2 ndc : TEXCOORD0; };
            v2f vert(uint vid : SV_VertexID)
            {
                v2f o;
                float2 p = float2((vid & 1u) * 4. - 1., (vid >> 1u) * 4. - 1.);
                o.pos = float4(p, UNITY_NEAR_CLIP_VALUE, 1.);
                o.ndc = p;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float2 ndc = i.ndc; ndc.y *= _ProjectionParams.x;
                float3 rd = normalize(_AG_CamFwd.xyz + _AG_CamRight.xyz * ndc.x * _AG_CamRight.w + _AG_CamUp.xyz * ndc.y * _AG_CamFwd.w);
                float D = _AG_Far.z;
                if (rd.y > 1e-3) D = min(D, -camPos().y / rd.y);
                float3 c = fogIn(camPos(), rd, max(D, 1.), _AG_Sun.w) * (.58 + .42 * vol(camPos() + rd * min(D, 150.)).g);
                return fin(c);
            }
            ENDCG
        }
    }
}
