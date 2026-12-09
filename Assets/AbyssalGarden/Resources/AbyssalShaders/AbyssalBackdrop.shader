// Fullscreen background, drawn after the skybox (so the sky never shows under water) and only where nothing solid is: the water in-scattering for each view direction, so the
// distance fades to the right colour at every depth (bright cyan near the surface, black in the deep, and the
// faint blue glow far overhead when you look up the Blue Hole from the abyss).
Shader "Abyssal/Backdrop"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Transparent-499" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "AbyssalCommon.cginc"
            struct v2f { float4 pos : SV_POSITION; float2 ndc : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                v2f o;
                AG_STEREO_INSTANCE(iid);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float2 p = float2((vid & 1u) * 4. - 1., (vid >> 1u) * 4. - 1.);
                o.pos = float4(p, UNITY_NEAR_CLIP_VALUE > .5 ? 5e-6 : .999995, 1.);
                o.ndc = p;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 rd = normalize(agViewRay(i.ndc));   // this eye's view ray
                float D = _AG_Far.z;
                if (rd.y > 1e-3) D = min(D, -camPos().y / rd.y);
                float3 c = fogIn(camPos(), rd, max(D, 1.), _AG_Sun.w) * (.58 + .42 * vol(camPos() + rd * min(D, 150.)).g);
                return fin(c);
            }
            ENDCG
        }
    }
}
