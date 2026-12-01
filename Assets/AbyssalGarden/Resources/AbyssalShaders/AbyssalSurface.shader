// The water surface seen from below (Snell's window, refracted sky and sun, reflected water), and the backdrop:
// what the water looks like beyond the drawn terrain, in every direction and at every depth.
Shader "Abyssal/Surface"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+50" }
        // pass 0: surface quad following the camera at y = 0
        Pass
        {
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "AbyssalCommon.cginc"
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            static const float2 QC[6] = { float2(-1., -1.), float2(1., -1.), float2(-1., 1.), float2(-1., 1.), float2(1., -1.), float2(1., 1.) };
            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                v2f o; float2 p = QC[vid % 6u];
                AG_STEREO_INSTANCE(iid);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = float3(camPos().x + p.x * 900., 0., camPos().z + p.y * 900.);
                o.pos = agClip(o.wp);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_AG_DryCount > .5 && dryDist(i.wp * agS()) < 0.) discard;   // no sea inside a building
                float3 v = i.wp - camPos(); float d = length(v); float3 V = v / d;
                float fl = ss(260., 60., d);
                float2 s = (tex2D(_AG_Water, i.wp.xz / 13.).ba + tex2D(_AG_Water, i.wp.zx / 4.7 + .2).ba * .7 + tex2D(_AG_Water, i.wp.xz / 37. + .6).ba * .8) * fl;
                float3 n = normalize(float3(-s.x * .8, -1., -s.y * .8));
                float ci = sat(dot(V, -n));
                float k = 1. - 1.769 * (1. - ci * ci);
                float win = ss(0., .22, k);
                float3 rr = refract(V, n, 1.33);
                float sd = max(dot(rr, _AG_Sun.xyz), 0.);
                float fr = pow(1. - sqrt(max(k, 0.)), 5.);
                float3 sky = (float3(.30, .78, 1.) * 1.3 * clamp(1. + 3.8 * (s.x * .6 - s.y * .8), .25, 3.) + float3(1., .95, .85) * (pow(sd, 60.) * 1.3 + pow(sd, 500.) * 12.)) * (1. - fr) * agDay();
                float z = zone(i.wp);
                float3 R = reflect(V, n);
                float3 refl = fogIn(i.wp + float3(0., -.01, 0.), R, 300., z) * 1.15;
                float3 c = lerp(refl, sky, win);
                return fin(fog(c, i.wp, z));
            }
            ENDCG
        }
    }
}
