// Kelp, grasses, ground cover and the deep-sea fronds: each instance is one bent, swaying ribbon built in the
// vertex shader (port of the original leaf shader), drawn with Graphics.RenderPrimitives.
Shader "Abyssal/Leaf"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" }

        CGINCLUDE
        #pragma target 4.5
        #include "AbyssalCommon.cginc"
        struct LeafData { float4 a; float4 b; uint c; };
        StructuredBuffer<LeafData> _AG_Leaves;
        int _AG_Base, _AG_Stride, _AG_Rows;
        float _AG_WidthMul, _AG_FarDist;

        struct v2f
        {
            float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2;
            nointerpolation float3 col : TEXCOORD3; nointerpolation float4 pr : TEXCOORD4; nointerpolation float2 sd : TEXCOORD5;
            nointerpolation float3 spc : TEXCOORD6; nointerpolation float4 gl : TEXCOORD7;
            UNITY_VERTEX_OUTPUT_STEREO   // VR: which eye (texture array slice) this copy is drawn into
            float cabin : SV_ClipDistance0;
        };

        float2 sway(float2 p, float h, float t)
        {
            float ph = dot(p, float2(.031, .017));
            float a = .024 * pow(max(h, 0.), 1.25);
            return a * (float2(sin(t * .5 + ph + h * .09), cos(t * .37 + ph * 1.3 + h * .07)) + .35 * float2(sin(t * 1.3 + ph * 3. + h * .3), cos(t * 1.1 + ph * 2. + h * .23)));
        }
        float shape2(float v) { return sin(3.14159 * sat(v)); }

        v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
        {
            v2f o;
            AG_STEREO_INSTANCE(iid);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            LeafData Lf = _AG_Leaves[_AG_Base + (int)iid * _AG_Stride];
            uint seg = vid / 6u, kk = vid % 6u;
            float side = (kk == 1u || kk == 4u || kk == 5u) ? 1. : 0.;
            float row = (float)seg + ((kk == 2u || kk == 3u || kk == 5u) ? 1. : 0.);
            float u = side * 2. - 1.;
            float v = sin(row / ((float)_AG_Rows - 1.) * 1.5708);
            int ty = (int)(Lf.c & 255u);
            float s1 = ((Lf.c >> 8) & 255u) / 255., s2 = ((Lf.c >> 16) & 255u) / 255., bend = ((Lf.c >> 24) & 255u) / 255.;
            float t = agT();
            float len = Lf.a.w, hA = Lf.b.w, wid = Lf.b.z * _AG_WidthMul;
            float cy = cos(Lf.b.x), sy = sin(Lf.b.x), ct = cos(Lf.b.y), st = sin(Lf.b.y);
            float3 d = float3(st * cy, ct, st * sy), pe = float3(ct * cy, -st, ct * sy), sdv = float3(-sy, 0., cy);
            // per type: pr = x sparkle prob, y translucency, z iridescence, w fluorescence; gl = bioluminescence
            float3 col = 0., spc = 0.; float4 pr = 0., gl = 0.; float2 shp = float2(.75, .7); float wav = 1., fls = 1.;
            float hsel = hs(s1 * 13.7 + s2 * 71.3);
            float3 pal4[4] = { float3(1., .62, .08), float3(.12, 1., .22), float3(.2, .85, 1.), float3(1., .3, .8) };
            float ph_ = hsel * .72; float3 palc = ph_ < .3 ? pal4[0] : ph_ < .6 ? pal4[1] : pal4[2];
            if (ty == 0) { col = lerp(float3(.11, .125, .022), float3(.04, .10, .04), s1); col = lerp(col, float3(.25, .17, .025), step(.72, s2)); pr = float4(.24, .9, 0., 0.); spc = palc; shp = float2(.5, .32); wav = 1.9; }
            else if (ty == 1) { col = float3(.10, .11, .035); pr = float4(0., .2, 0., 0.); shp = float2(.05, .1); wav = .3; fls = .3; }
            else if (ty == 2) { col = lerp(float3(.05, .20, .16), float3(.12, .26, .22), s1); col = lerp(col, float3(.30, .14, .24), step(.85, s2)); pr = float4(.05, 1.0, .25, 0.); spc = float3(.6, 1., .9); shp = float2(.45, .35); wav = 2.2; }
            else if (ty == 3) { col = lerp(float3(.02, .05, .065), float3(.05, .03, .08), s1); col = lerp(col, float3(.09, .03, .09), step(.8, s2)); pr = float4(.2, .85, .55, .02); spc = lerp(float3(.5, .35, 1.), float3(.2, 1., .7), step(.6, hsel)); shp = float2(.7, .6); wav = 2.4; }
            else if (ty == 4) { col = lerp(float3(.30, .15, .02), float3(.42, .25, .04), s1); pr = float4(.2, 1., .1, 0.); spc = float3(1., .85, .5); shp = float2(.5, .4); wav = 1.8; }
            else if (ty == 5) { col = lerp(float3(.85, .05, .40), float3(.60, .10, .80), step(.7, s1)); col = lerp(col, float3(.95, .25, .55), step(.75, s2)); pr = float4(.22, .8, 0., .30); spc = float3(1., .35, .8); shp = float2(.6, .6); fls = 2.; }
            else if (ty == 6) { col = lerp(float3(.80, .16, .16), float3(.92, .36, .42), s1); pr = float4(.06, 1., 0., .10); spc = float3(1., .5, .5); shp = float2(.4, .3); wav = 2.; }
            else if (ty == 7) { col = lerp(float3(.05, .40, .36), float3(.10, .52, .58), s1); pr = float4(.1, .9, .2, .04); spc = float3(.3, 1., .9); shp = float2(.6, .5); }
            else if (ty == 8) { col = lerp(float3(.55, .12, .04), float3(.78, .32, .06), s1); col = lerp(col, float3(.85, .7, .4), step(.85, s2)); pr = float4(.04, .55, 0., .05); spc = float3(1., .8, .4); shp = float2(.15, .2); wav = .5; fls = .35; }
            else if (ty == 9) { col = float3(.02, .09, .11); pr = float4(.0, .9, .2, 0.); shp = float2(.5, .4); wav = 1.6; gl = float4(lerp(float3(.05, .7, 1.), float3(.1, 1., .65), s2), 1.); }
            else if (ty == 10) { col = lerp(float3(.55, .45, .32), float3(.7, .62, .5), s1); pr = float4(.0, .8, 0., .02); shp = float2(.4, .3); wav = 1.2; fls = .6; }
            else if (ty == 11) { col = lerp(float3(.7, .04, .05), float3(.9, .12, .1), s1); pr = float4(.0, 1., 0., .1); shp = float2(.6, .5); wav = .8; fls = 1.4; }
            else if (ty == 12) { col = float3(.08, .02, .07); pr = float4(.0, .9, .3, 0.); shp = float2(.5, .4); wav = 1.6; gl = float4(lerp(float3(1., .2, .75), float3(1., .65, .2), step(.6, s2)), 1.); }
            else { col = lerp(float3(.25, .2, .45), float3(.5, .3, .6), s1); pr = float4(.0, .9, .2, 0.); shp = float2(.6, .5); wav = 1.4; fls = 1.6; gl = float4(lerp(float3(.45, .35, 1.), float3(.3, .9, 1.), step(.5, s2)), .55); }
            pr.x = step(hs(s1 * 91.7 + s2 * 37.1 + Lf.b.x), pr.x);
            float k = (bend - .3) * 2.0 + sin(t * (.8 + s1) * fls + s2 * 40. + hA * .25) * .10 * fls;
            float wph = v * (3. + 5. * s2) + s1 * 30. + t * 1.1;
            float wv = sin(wph) * .12 * wav;
            float kq = k * 1.7; float ka = abs(kq) < .06 ? .06 : kq;
            float sK = sin(ka * v), cK = cos(ka * v);
            float3 c = Lf.a.xyz + len * (d * (sK / ka) + pe * ((1. - cK) / ka + wv * v));
            float sl = sK + wv + cos(wph) * .10 * wav * v * (3. + 5. * s2);
            float3 N = normalize(pe * cK - d * sl), T0 = normalize(d * cK + pe * sl);
            float tw = (s1 - .5) * 2.4 * v + sin(t * .9 + s2 * 20.) * .25 * v;
            float3 S = sdv * cos(tw) + N * sin(tw), N2 = N * cos(tw) - sdv * sin(tw);
            float shape = pow(max(sin(3.14159 * pow(v, shp.x)), 0.), shp.y);
            float cd = distance(Lf.a.xyz, camPos());
            float nearK = 1. - ss(26., 40., cd);
            float farK = (1. - ss(_AG_FarDist * .8, _AG_FarDist, cd)) * ss(.6, 2.2, distance(c, camPos())) * ss(len * 1.1 + .5, len * 2.2 + 1.2, distance(Lf.a.xyz + d * (len * .5), camPos()));
            float ruf = sin(v * 10. + s2 * 30. + t * .6) * wid * .36 * u * shape2(v) * nearK;
            float w = wid * .5 * shape;
            float3 p = c + S * (u * farK * w) + N2 * ruf;
            float2 sw = sway(Lf.a.xz, hA + (p.y - Lf.a.y), t);
            p.x += sw.x; p.z += sw.y;
            o.pos = agClip(p);
            o.wp = p;
            o.cabin = cabinClip(p);
            o.n = normalize(N2 + S * u * .55 - T0 * cos(v * 10. + s2 * 30. + t * .6) * u * .7 * nearK);
            o.uv = float2(u, v);
            o.col = col; o.pr = pr; o.sd = float2(s1, s2); o.spc = spc; o.gl = gl;
            return o;
        }
        ENDCG

        Pass
        {
            Cull Off
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float dist = length(i.wp - camPos());
                float ca = caus2(i.wp, dist);
                float3 V = normalize(camPos() - i.wp), L = _AG_Sun.xyz;
                float3 n = normalize(i.n); if (dot(n, V) < 0.) n = -n; // double-sided: face the viewer
                float z = zone(i.wp);
                float4 lt = tex2D(_AG_Detail, float2(i.uv.x * .13 + i.sd.x * 3.7, i.uv.y * .8 + i.sd.y * 5.3));
                float4 vv = vol(i.wp + float3(0., .8, 0.));
                float3 E = sunE(i.wp.y, z) * shadowV(i.wp + L * .3);
                float ndl = dot(n, L);
                float3 alb = i.col * (.72 + .28 * ss(0., .25, abs(i.uv.x))) * lerp(.5, 1.12, i.uv.y) * (1. - .45 * ss(30., 8., dist) * ss(.6, 1., sin(i.uv.y * 40. - abs(i.uv.x) * 7. + i.sd.x * 40.))) * (.58 + .42 * ss(0., .13, abs(i.uv.x))) * (.5 + 1.0 * lt.b) * (.65 + .7 * lt.a);
                float ndv = sat(dot(n, V));
                float3 ir = .5 + .5 * cos(AG_TAU * (float3(0., .33, .67) + ndv * 1.1 + i.sd.x * .22 + i.uv.y * .5 + .55));
                alb = lerp(alb, alb * .5 + ir * float3(.15, .13, .30), i.pr.z * (1. - ndv) * .8);
                float tr = (max(-ndl, 0.) * .85 + .15) * i.pr.y;
                float3 trc = alb * lerp(1., float3(1.5, 1.4, .75), sat(i.pr.y) * (1. - i.pr.z));
                float aov = sat((vv.r - .5) * 6.) * lerp(.4, 1., i.uv.y);
                float3 am = (amb(i.wp, n, vv.g, z) + amb(i.wp, -n, vv.g, z) * i.pr.y * .55 * float3(1.1, 1.15, .7) + side(i.wp, n, sat((vv.r - .5) * 4.), z) * .6) * (.3 + .7 * aov);
                float3 c = E * (.06 + ca * 1.5) * (alb * max(ndl, 0.) + trc * tr) + alb * am;
                float3 H = normalize(V + L);
                c += E * (pow(sat(dot(n, H)), 40.) * (.45 + ir * i.pr.z * 2.) + pow(sat(dot(n, H)), 9.) * .07) + am * ir * i.pr.z * pow(1. - ndv, 3.) * 1.5;
                c += E * trc * i.pr.y * pow(sat(dot(-V, L)), 3.) * 1.2;
                c += alb * i.pr.w * (.5 + 3. * dot(am + E * .3, float3(.1, .5, .5)));
                // headlamp and vent light, with light passing through the thin fronds
                float3 lsp; float3 lE = lampAt(i.wp, n, V, .4, lsp);
                float3 lB = lampE(i.wp) * sat(dot(-n, normalize(_AG_Lamp.xyz - i.wp * agS()))) * i.pr.y * .6;
                float3 vE = ventsAt(i.wp, n);
                c += alb * (lE + vE) + trc * (lB + vE * i.pr.y * .5) + lsp * .5;
                // sparkle: whole-leaf glints that twinkle slowly
                float tw = pow(.5 + .5 * sin(agT() * (.5 + i.sd.y * 1.4) + i.sd.x * 90.), 5.);
                float m = ss(.2, .0, abs(i.uv.y - (.35 + .45 * i.sd.y))) * (1. - i.uv.x * i.uv.x);
                float lit = .35 + E.g * 1.2 + dot(lE, .4);
                c += i.spc * i.pr.x * (.1 + tw) * m * lit * .6;
                // bioluminescence: slow pulses, with waves of light running up the frond
                if (i.gl.w > 0.)
                {
                    float pulse = .45 + .55 * sin(agT() * (.35 + i.sd.x * .7) + i.sd.y * 30.);
                    float wave = ss(.75, 1., sin(i.uv.y * 7. - agT() * (1.4 + i.sd.y) + i.sd.x * 20.));
                    float edge = .35 + .65 * ss(.2, 1., abs(i.uv.x));
                    c += i.gl.rgb * i.gl.w * (pulse * .5 + wave * 1.4) * edge * lerp(.4, 1., i.uv.y) * .9 * _AG_Deep.z;
                }
                return fin(fog(c, i.wp, z));
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            Cull Off ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            float4 fragDepth(v2f i) : SV_Target { return 0; }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            float4 fragDepth(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
