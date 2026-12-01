// Volumetric light: sun shafts through the rippling surface (march through the caustic pattern, shadowed by the
// skylight volume, stopped by the scene depth), and the visible beam of the diver's headlamp in the dark.
Shader "Abyssal/Rays"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" }
        Pass
        {
            Blend One One
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "AbyssalCommon.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            int _AG_RaySteps;
            struct v2f { float4 pos : SV_POSITION; float2 ndc : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                v2f o;
                AG_STEREO_INSTANCE(iid);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float2 p = float2((vid & 1u) * 4. - 1., (vid >> 1u) * 4. - 1.);
                o.pos = float4(p, UNITY_NEAR_CLIP_VALUE, 1.);
                o.ndc = p;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 rv = agViewRay(i.ndc);   // this eye's view ray (forward length 1, so rl * eye depth = distance)
                float rl = length(rv); float3 rd = rv / rl;
                float2 suv = i.pos.xy / _ScreenParams.xy;
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, suv);
                float zl = LinearEyeDepth(raw) / agS();   // scene depth in design space
                float3 ro = camPos();
                float3 acc = 0.;
                float j = ign(i.pos.xy);
                int N = _AG_RaySteps;
                float2 dry[AG_MAX_DRY]; dryRay(ro, rd, dry);   // where this ray is inside a building (no water there)
                // sun shafts
                if (_AG_Time.w > 0.)
                {
                    float tm = min(zl * rl, 120.);
                    if (rd.y > 1e-4) tm = min(tm, -ro.y / rd.y);
                    float3 sx = _AG_Sun.xyz; float3 k = kd(_AG_Sun.w); float3 sgz = sg(_AG_Sun.w);
                    float dt = tm / N;
                    float3 a = 0.;
                    [loop] for (int n = 0; n < N; n++)
                    {
                        float tt = (n + j) * dt;
                        float3 p = ro + rd * tt;
                        float4 vv = vol(p);
                        float vis = ss(.1, .8, vv.g);
                        float2 qq = p.xz - sx.xz * (p.y / sx.y);
                        float pat = ss(.3, .7, tex2Dlod(_AG_Water, float4(qq / 27., 0., 2.5)).r) * ss(.15, .6, tex2Dlod(_AG_Water, float4(qq.yx / 11. + .3, 0., 2.)).r);
                        float mist = sat(1. - (vv.r - .5) * 3.4);
                        a += exp(-sgz * tt + k * (p.y / sx.y)) * deepAtt(p.y) * (vis * (.012 + pat * 6.) * (1. + 1.2 * mist * mist)) * step(0., cabinClipNoDry(p)) * (1. - inDry(tt, dry));
                    }
                    float mu = max(dot(rd, sx), 0.);
                    float ph = lerp(.2 + 2.0 * mu * mu * mu, .8, _AG_Sun.w);
                    float3 wc = lerp(_AG_WaterCol.rgb + float3(.04, .07, .05), PCOL + float3(.28, .16, .12), _AG_Sun.w);
                    acc += min(a * dt * sgz * wc * SUNC * ph * _AG_Time.w * (1. - .55 * _AG_Sun.w), 20.);
                }
                // headlamp beam scattering in the water (with marine-snow sparkle in it)
                if (_AG_Lamp.w + _AG_Lamp2.w + _AG_Flood.w > 0. && _AG_Far.w * _AG_BeamScale > 0.)
                {
                    float tm = min(zl * rl, 45.);
                    float dt = tm / N;
                    float3 a = 0.;
                    [loop] for (int n = 0; n < N; n++)
                    {
                        float tt = (n + j) * dt;
                        float3 p = ro + rd * tt;
                        a += lampE(p) * exp(-_AG_Sigma.rgb * tt) * ss(.4, 2.5, length(p * agS() - _AG_Lamp.xyz)) * step(0., cabinClipNoDry(p)) * (1. - inDry(tt, dry));
                    }
                    float g = .55 + .45 * pow(max(dot(rd, _AG_LampDir.xyz), 0.), 4.);
                    acc += a * dt * float3(.010, .016, .022) * .2 * g * _AG_Far.w * _AG_BeamScale; // a faint bluish cone (scattering, not the red-heavy absorption)
                }
                return float4(acc * _AG_Time.y, 0.);
            }
            ENDCG
        }
    }
}
