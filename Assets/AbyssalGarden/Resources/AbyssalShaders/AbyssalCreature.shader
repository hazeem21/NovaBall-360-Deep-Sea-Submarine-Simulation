// Animated creatures, all moved in the vertex shader from per-instance parameters: fish and mantas (ports of the
// original), lanternfish, anglerfish, hadal snailfish and jellyfish bells (new).
Shader "Abyssal/Creature"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 0
        [Toggle] _ZWrite ("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" }

        CGINCLUDE
        #pragma target 4.5
        #include "AbyssalCommon.cginc"
        StructuredBuffer<float4> _AG_Data;
        int _AG_Kind;

        struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; uint iid : SV_InstanceID; };
        struct v2f
        {
            float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float3 op : TEXCOORD2;
            nointerpolation float4 sd : TEXCOORD3; float aux : TEXCOORD4;
            UNITY_VERTEX_OUTPUT_STEREO   // VR: which eye (texture array slice) this copy is drawn into
            float cabin : SV_ClipDistance0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            AG_STEREO_INSTANCE(v.iid);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float4 a = _AG_Data[v.iid * 2u], b = _AG_Data[v.iid * 2u + 1u];
            float t = agT();
            float3 w, n;
            o.sd = float4(b.x, b.z, b.w, a.w);
            if (_AG_Kind == 1)
            {
                // manta: wide circles, banking, with a travelling wave along the wings
                float R = a.w, sz = b.z;
                float ta = t * b.y + b.x;
                float3 P = a.xyz + float3(R * cos(ta), 2.5 * sin(2. * ta + b.w), R * .75 * sin(ta));
                float3 T = normalize(float3(-R * sin(ta), 5. * cos(2. * ta + b.w), R * .75 * cos(ta))) * sign(b.y);
                float3 S = normalize(cross(float3(0., 1., 0.), T)); float3 Up = cross(T, S);
                float bank = -.28 * sign(b.y);
                float3 S2 = S * cos(bank) + Up * sin(bank); Up = Up * cos(bank) - S * sin(bank); S = S2;
                float u = v.uv.x, au = abs(u);
                float fp = t * 1.25 + b.w * 5. - au * 1.2;
                float amp = .36 * pow(au, 1.6);
                float3 l = v.vertex.xyz;
                l.y += amp * sin(fp) - .1 * sin(t * 1.25 + b.w * 5.);
                float tail = ss(-.5, -1.9, l.z) * step(au, .001);
                l.x += tail * sin(t * .8 + l.z * 2.) * .12;
                float sl = (.576 * pow(au, .6) * sin(fp) - .43 * pow(au, 1.6) * cos(fp)) * sign(u);
                float3 ln = normalize(float3(v.normal.x - sl * v.normal.y, v.normal.y + sl * v.normal.x, v.normal.z));
                w = P + (S * l.x + Up * l.y + T * l.z) * sz;
                n = S * ln.x + Up * ln.y + T * ln.z;
                o.sd = float4(b.w, b.z, 0., 0.);
            }
            else if (_AG_Kind == 4)
            {
                // jellyfish bell: contracts and relaxes, drifting upward a little on every pulse
                float3 P; float pulse; jellyFrame(a, b, t, P, pulse);
                float sz = a.w;
                float3 l = v.vertex.xyz;
                float rim = v.uv.x;
                l.xz *= 1. - .24 * pulse * (.4 + .6 * rim);
                l.y *= 1. + .14 * pulse;
                float wob = sin(t * .4 + b.x * 20.) * .12;
                float cw = cos(wob), sw = sin(wob);
                l = float3(l.x, l.y * cw - l.z * sw, l.y * sw + l.z * cw);
                w = P + l * sz;
                n = normalize(float3(v.normal.x * cw, v.normal.y * cw - v.normal.z * sw, v.normal.y * sw + v.normal.z * cw));
                o.sd = float4(b.x, b.z, b.w, pulse);
            }
            else
            {
                // fish family: schools circling with vertical weaving (original), lanternfish, anglers, snailfish
                float3 P, T, S, U, h; fishFrame(a, b, t, P, T, S, U, h);
                float rate = _AG_Kind == 3 ? 3. : _AG_Kind == 5 ? 5. : 9.;
                float3 l = v.vertex.xyz * b.z * (.75 + .5 * h.z);
                l.z += sin(t * rate + b.x * 50. + l.x * 5.) * .22 * (.25 * b.z - l.x);
                w = P + T * l.x + U * l.y + S * l.z;
                n = T * v.normal.x + U * v.normal.y + S * v.normal.z;
            }
            o.wp = w; o.n = n; o.op = v.vertex.xyz; o.aux = v.uv.x;
            o.cabin = cabinClip(w);
            o.pos = agClip(w);
            return o;
        }
        ENDCG

        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            // No VFACE input: in VR (single-pass instanced) it cannot sit next to the eye-index inputs on D3D.
            // The back of a surface is recognised by its normal pointing away from the camera instead.
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.n); if (dot(n, camPos() - i.wp) < 0.) n = -n;
                float3 L = _AG_Sun.xyz, V = normalize(camPos() - i.wp);
                float z = zone(i.wp); float4 vv = vol(i.wp);
                float dist = length(i.wp - camPos());
                float3 lsp; float3 lE = lampAt(i.wp, n, V, .6, lsp);
                float3 vE = ventsAt(i.wp, n);
                float3 c;
                if (_AG_Kind == 1)
                {
                    float3 ca = caus(i.wp, dist);
                    float4 tx = tex2D(_AG_Detail, i.op.xz * .9 + i.sd.x);
                    n = normalize(n + (float3(tx.r, 0., tx.g) - float3(.5, 0., .5)) * .5);
                    float top = ss(-.2, .25, normalize(i.n).y);
                    float au = abs(i.op.x);
                    float gill = ss(.25, .0, abs(au - .13) * 8.) * ss(.04, .12, i.op.z) * ss(.34, .26, i.op.z) * ss(.2, .8, sin(i.op.z * 110.));
                    float3 belly = float3(.13, .17, .21) * (.6 + .6 * tx.b) * (1. - .7 * gill);
                    belly = lerp(belly, float3(.05, .08, .11), sat(ss(.45, .9, au + tx.a * .35) + ss(-.1, -.4, i.op.z + tx.b * .2) * .7));
                    float3 back = float3(.04, .065, .10) + float3(.10, .16, .2) * ss(.5, .75, tx.a);
                    back = lerp(back, float3(.36, .46, .52), ss(.25, .0, abs(au - .26) * 3.5 + abs(i.op.z - .12) * 5.) * .8);
                    float3 alb = lerp(belly, back, top);
                    float3 E = sunE(i.wp.y, z) * shadowV(i.wp + n * .3);
                    float ndv = sat(dot(n, V));
                    float3 ir = .5 + .5 * cos(AG_TAU * (float3(0., .33, .67) + ndv * 1.1 + tx.a * 1.5 + .55));
                    float3 fillN = float3(n.x, abs(n.y) * .55 + .25, n.z);
                    c = alb * (E * sat(dot(n, L)) * (.3 + ca) + amb(i.wp, fillN, vv.g, z) * 1.1 + side(i.wp, n, 1., z) * .8 + lE + vE);
                    c += ir * float3(.35, .16, .6) * (.07 + .22 * tx.b) * (.4 + E.g * .2 * ca.g) * (1. - top * .3);
                    c += E * pow(sat(dot(n, normalize(V + L))), 30.) * .5 * (.3 + ca) + lsp;
                    float3 sky = amb(i.wp, float3(0., 1., 0.), vv.g, z);
                    c += alb * sky * ca * .45 * (1. - top) + sky * pow(1. - ndv, 3.) * .35;
                    return fin(fog(c, i.wp, z));
                }
                if (_AG_Kind == 4)
                {
                    // jelly bell (additive): glowing rim and radial canals, faint body lit by whatever light there is
                    float3 jc = jellyCol(i.sd.y);
                    float ndv = abs(dot(n, V));
                    float fres = pow(1. - ndv, 2.5);
                    float ang = atan2(i.op.z, i.op.x);
                    float canal = ss(.82, 1., cos(ang * 8.)) * ss(.15, .7, i.aux);
                    float rim = ss(.8, 1., i.aux);
                    float pulseGlow = .55 + .45 * i.sd.w;
                    float glow = i.sd.z * _AG_Deep.z;
                    float3 lit = (sunE(i.wp.y, z) * .25 + amb(i.wp, n, vv.g, z) * .6 + lE * .5 + vE * .4);
                    c = jc * (fres * .6 + canal * .35 + .05) * lit;
                    c += jc * glow * (rim * 1.6 * pulseGlow + canal * .9 * i.sd.w + fres * .5 + .05);
                    c *= fogT(i.wp, z) * ss(.6, 3., dist); // fade out right in front of the camera
                    return float4(clamp(c, 0., 4.) * _AG_Time.y, 0.);
                }
                float3 E = sunE(i.wp.y, z) * shadowV(i.wp);
                float3 alb, emi = 0.;
                float spec = 1.6;
                if (_AG_Kind == 2)
                {
                    // lanternfish: dark silver, a row of blue photophores along the belly
                    alb = lerp(float3(.12, .14, .17), float3(.03, .04, .06), ss(-.05, .15, i.op.y));
                    float row = ss(.035, .0, abs(i.op.y + .07 + .02 * i.op.x)) * ss(.35, .5, frac(i.op.x * 11. + .5) * (1. - frac(i.op.x * 11. + .5)) * 4.);
                    float blink = .6 + .4 * sin(agT() * 2. + i.sd.x * 80.);
                    emi = float3(.2, .6, 1.) * row * blink * 2.2 * _AG_Deep.z;
                    emi += float3(.3, .7, 1.) * ss(.03, .0, length(i.op.xy - float2(.36, .05))) * 2. * _AG_Deep.z; // eye spot
                }
                else if (_AG_Kind == 3)
                {
                    // anglerfish: near-black, rough skin, pale teeth
                    float4 tx = tex2D(_AG_Detail, i.op.xy * 2.5 + i.sd.x);
                    alb = float3(.035, .03, .035) * (.6 + .8 * tx.b);
                    alb = lerp(alb, float3(.75, .72, .62), step(.4, i.aux) * step(i.aux, .6));
                    spec = .8;
                }
                else if (_AG_Kind == 5)
                {
                    // hadal snailfish: pale, pink and translucent
                    alb = lerp(float3(.85, .65, .62), float3(.6, .4, .45), ss(-.05, .2, i.op.y));
                    emi = alb * (dot(lE, .33) * .35 + .02 * _AG_Deep.z);
                }
                else
                {
                    alb = lerp(float3(.50, .68, .80), float3(.10, .22, .40), ss(-.05, .2, i.op.y));
                    alb = lerp(alb, float3(.95, .8, .3), step(.86, frac(i.sd.x * 7.7)) * .6);
                }
                c = alb * (E * (.25 + .75 * sat(dot(n, L))) + amb(i.wp, n, vv.g, z) * 1.3 + lE + vE) + emi;
                c += E * pow(sat(dot(n, normalize(V + L))), 24.) * spec + float3(.3, .6, .7) * pow(1. - sat(dot(n, V)), 3.) * .25 * vv.g * deepAtt(i.wp.y) + lsp;
                return fin(fog(c, i.wp, z));
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ZWrite [_ZWrite] ColorMask 0 Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            float4 fragDepth(v2f i) : SV_Target { if (_AG_Kind == 4) discard; return 0; }
            ENDCG
        }
    }
}
