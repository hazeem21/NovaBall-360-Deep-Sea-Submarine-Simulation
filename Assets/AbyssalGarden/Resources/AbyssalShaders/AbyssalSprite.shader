// Camera-facing sprites, all premultiplied alpha (alpha 0 = additive): bubbles, kelp glints, marine snow and
// plankton (ports of the original), plus vent smoke, vent glows, anglerfish lures and jellyfish tentacles.
// One keyword variant per kind (AG_K0..AG_K6), so no kind pays for another's code.
Shader "Abyssal/Sprite"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local AG_K0 AG_K1 AG_K2 AG_K3 AG_K4 AG_K5 AG_K6
            #include "AbyssalCommon.cginc"
            StructuredBuffer<float4> _AG_Data;

            struct v2f
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float4 pr : TEXCOORD1; float3 wp : TEXCOORD2; nointerpolation float4 col : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO   // VR: which eye this copy is drawn into
                float cabin : SV_ClipDistance0;
            };

            static const float2 QC[6] = { float2(-1., -1.), float2(1., -1.), float2(-1., 1.), float2(-1., 1.), float2(1., -1.), float2(1., 1.) };
            float3 camR() { return UNITY_MATRIX_V[0].xyz; }
            float3 camU() { return UNITY_MATRIX_V[1].xyz; }
            float3 camF() { return -UNITY_MATRIX_V[2].xyz; }

            v2f vertMain(uint vid, uint iid);
            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                AG_STEREO_INSTANCE(iid);   // VR: which eye, and the real instance number
                v2f o = vertMain(vid, iid);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.cabin = cabinClip(o.wp); // nothing inside the submarine's cabin
                return o;
            }

            v2f vertMain(uint vid, uint iid)
            {
                v2f o = (v2f)0;
                float t = agT();
                float2 q = QC[vid % 6u];
                o.uv = q;
            #if defined(AG_K2)
                // drifting particles in a box that wraps around the camera: marine snow and deep plankton
                float4 a = _AG_Data[iid];
                float B = 44.;
                float3 p = a.xyz * B + float3(t * .22, t * .05 - t * .12 * _AG_Deep.w, t * .13) + .5 * float3(sin(t * .3 + a.x * 60.), sin(t * .23 + a.y * 50.), cos(t * .27 + a.z * 70.));
                p = camPos() + (frac((p - camPos()) / B + .5) - .5) * B;
                float d = length(p - camPos());
                float sz = (.012 + .045 * a.w * a.w * a.w) * (1. + .6 * _AG_Deep.w);
                float3 w = p + (camR() * q.x + camU() * q.y) * max(sz, d * .0011);
                o.pos = agClip(w); o.wp = p;
                float fade = ss(B * .5, B * .32, d) * ss(.6, 2.5, d) * min(1., sz / (d * .0011)) * ss(-.3, -1.5, p.y);
                float tw = .6 + .4 * sin(t * (1. + a.w * 2.) + a.x * 100.);
                o.pr = float4(fade * tw, shadowV(p), a.w, d);
                o.col = float4(a.x, a.y, 0., 0.);
                return o;
            #else
                float4 a = _AG_Data[iid * 2u], b = _AG_Data[iid * 2u + 1u];
              #if defined(AG_K0)
                // bubbles rising from vents, wobbling, growing as they rise
                float life = frac(t * b.y / b.z + b.x);
                float h = life * b.z;
                float3 p = a.xyz + float3(0., h, 0.);
                float wob = b.w * (.3 + h * .035);
                p.x += sin(t * 1.7 + b.x * 50. + h * .6) * wob + sin(h * .13 + b.x * 9.) * b.w * 2.;
                p.z += cos(t * 1.3 + b.x * 33. + h * .5) * wob + cos(h * .11 + b.x * 7.) * b.w * 2.;
                float sz = a.w * (.55 + .7 * life) * ss(0., .03, life) * ss(0., -1.2, p.y);
                float3 w = p + (camR() * q.x + camU() * q.y) * sz;
                o.pos = agClip(w); o.wp = p;
                float pxr = sz / max(length(p - camPos()), 1e-3) / max(_AG_CamFwd.w, 1e-3) * _ScreenParams.y * .5; // radius in pixels
                o.pr = float4(b.x, sz, shadowV(p), 1.5 / max(pxr, 1.));
                return o;
              #elif defined(AG_K1)
                // glints: kelp sparkles (lit by the sun) or self-lit bioluminescent motes
                float3 p = a.xyz;
                float ph = dot(a.xz, float2(.031, .017)), hA = a.w, am = .024 * pow(max(hA, 0.), 1.25);
                p.xz += am * (float2(sin(t * .5 + ph + hA * .09), cos(t * .37 + ph * 1.3 + hA * .07)) + .35 * float2(sin(t * 1.3 + ph * 3. + hA * .3), cos(t * 1.1 + ph * 2. + hA * .23)));
                p += .1 * float3(sin(t * .7 + b.x * 50.), sin(t * .9 + b.x * 70.), cos(t * .8 + b.x * 90.)) * (1. + b.w * 4.);
                float d = length(p - camPos());
                if (d > 120. || dot(p - camPos(), camF()) < -1.) { o.pos = float4(0., 0., -2., 1.); return o; }
                float tw = pow(.5 + .5 * sin(t * (.35 + .9 * hs(b.x)) + b.x * 100.), 4.);
                float sz = min(max(b.z, d * .0026), d * .0045);
                float3 w = p + (camR() * q.x + camU() * q.y) * sz;
                o.pos = agClip(w); o.wp = p;
                float z = zone(p);
                float lit = b.w > .5 ? 2.2 * _AG_Deep.z : .3 + 1.8 * shadowV(p) * sunE(p.y, z).g + dot(lampE(p), .5);
                float e = b.z / sz;
                float3 pal = b.y < .3 ? float3(1., .62, .08) : b.y < .6 ? float3(.12, 1., .22) : b.y < .8 ? float3(.2, .85, 1.) : float3(1., .3, .8);
                o.col = float4(pal * (.12 + tw * 1.7) * lit * e * e * fogT(p, z) * ss(.4, 1.5, d) * 17., 0.);
                return o;
              #elif defined(AG_K3)
                // vent smoke: dark mineral plumes billowing up, glowing hot at the mouth
                float life = frac(t * b.y / b.z + b.x);
                float3 p = a.xyz + float3(0., life * b.z, 0.);
                p.x += (sin(t * .4 + b.x * 30. + life * 5.) * 1.2 + sin(b.x * 61.) * 2.) * b.w * life;
                p.z += (cos(t * .37 + b.x * 47. + life * 4.) * 1.2 + cos(b.x * 53.) * 2.) * b.w * life;
                float sz = a.w * (.5 + life * 3.2);
                float3 w = p + (camR() * q.x + camU() * q.y) * sz;
                o.pos = agClip(w); o.wp = p;
                o.pr = float4(life, b.x, sz, 0.);
                return o;
              #elif defined(AG_K4)
                // soft glows (vent mouths)
                float3 p = a.xyz;
                float d = length(p - camPos());
                float sz = a.w * (1. + .15 * sin(t * 2.3 + b.w * 40.));
                float3 w = p + (camR() * q.x + camU() * q.y) * sz;
                o.pos = agClip(w); o.wp = p;
                float fl = .8 + .2 * sin(t * 7. + b.w * 30.) * sin(t * 3.1 + b.w * 9.);
                o.col = float4(b.rgb * fl * 1.4 * fogT(p, 0.) * ss(.5, 3., d), 0.);
                return o;
              #elif defined(AG_K5)
                // anglerfish lure: a bright bead at the tip of the stalk with a soft halo
                float3 P, T, S, U, h; fishFrame(a, b, t, P, T, S, U, h);
                float sc = b.z * (.75 + .5 * h.z);
                float3 p = P + T * (.8 * sc) + U * (.46 * sc);
                float d = length(p - camPos());
                float sz = max(.45 * sc, d * .004);
                float3 w = p + (camR() * q.x + camU() * q.y) * sz;
                o.pos = agClip(w); o.wp = p;
                float pulse = .55 + .45 * pow(.5 + .5 * sin(t * (.8 + hs(b.x)) + b.x * 60.), 3.);
                o.col = float4(lerp(float3(.3, .9, 1.), float3(.7, 1., .8), hs(b.x + 1.)) * pulse * 3. * fogT(p, 0.) * _AG_Deep.z, 0.);
                o.pr = float4(.45 * sc / sz, 0., 0., 0.);
                return o;
              #else
                // jellyfish tentacles: 8 per jelly, 10 segments each
                float3 P; float pulse; jellyFrame(a, b, t, P, pulse);
                uint tt = vid / 60u, sgm = (vid % 60u) / 6u;
                float side = q.x, f = ((float)sgm + (q.y * .5 + .5)) / 10.;
                float sz = a.w;
                float ang = tt / 8. * AG_TAU + b.x * 7.;
                float Lt = sz * (2.5 + 4.5 * hs(b.x * 13. + tt));
                float3 root = P + float3(cos(ang), 0., sin(ang)) * sz * .82 * (1. - .24 * pulse);
                float3 p = root + float3(0., -f * Lt, 0.);
                p.x += sin(t * .9 + f * 5. + tt * 1.7 + b.x * 9.) * .25 * f * Lt * .35;
                p.z += cos(t * .8 + f * 4.3 + tt * 2.3 + b.x * 5.) * .25 * f * Lt * .35;
                p += float3(cos(ang), 0., sin(ang)) * f * sz * .5 * (1. + pulse);
                float d = length(p - camPos());
                float wdt = max(.012 * sz * (1. - f * .7), d * .0012);
                float3 ax = normalize(cross(float3(0., 1., 0.), normalize(p - camPos())) + 1e-4);
                float3 w = p + ax * side * wdt;
                o.pos = agClip(w); o.wp = p;
                o.uv = float2(side, f);
                float3 jc = jellyCol(b.z);
                float glow = b.w * _AG_Deep.z * (.25 + .5 * pulse) * (1. - f * .8);
                float3 lit = lampE(p) * .3 + sunE(p.y, 0.) * .08;
                o.col = float4(jc * (glow + lit) * fogT(p, 0.) * min(1., .012 * sz / wdt + .2) * ss(.6, 3., d), 0.);
                return o;
              #endif
            #endif
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t = agT();
            #if defined(AG_K2)
                float r = length(i.uv);
                float m = ss(1., .2, r);
                float z = zone(i.wp);
                float3 c = (sunE(i.wp.y, z) * i.pr.y * .8 + amb(i.wp, float3(0., 1., 0.), 1., z) * .3) * lerp(1., float3(.7, 1., .9), i.pr.z);
                c += lampE(i.wp) * .55;
                // a few drifting specks are living plankton that flash in the dark
                float flash = pow(.5 + .5 * sin(t * (.25 + i.col.x * .5) + i.col.y * 90.), 14.) * step(.8, i.pr.z);
                c += float3(.15, .75, 1.) * flash * 2.5 * _AG_Deep.w * _AG_Deep.z;
                return float4(min(max(c * m * m * i.pr.x * exp(-sg(z).g * i.pr.w), 0.), 8.) * _AG_Time.y, 0.);
            #elif defined(AG_K0)
                float an = atan2(i.uv.y, i.uv.x + 1e-4);
                float big = ss(.04, .22, i.pr.y);
                float r = length(i.uv) / (.9 + big * .05 * sin(an * 3. + t * 5. + i.pr.x * 40.) + big * .02 * sin(an * 5. - t * 7.));
                float aa = min(i.pr.w, .9); // antialiasing width from the vertex shader (fwidth here trips an FXC bug)
                float disc = 1. - ss(1. - aa, 1., r);
                float rim = ss(.55, .98, r);
                float hl = ss(.34, .0, length(i.uv - float2(-.36, .42))) + .5 * ss(.2, .0, length(i.uv - float2(.4, -.42)));
                float z = zone(i.wp);
                float3 E = sunE(i.wp.y, z) * (.25 + .75 * i.pr.z) + lampE(i.wp);
                float3 hi = fogIn(i.wp, float3(0., 1., 0.), 80., z) * 1.5, lo = fogIn(i.wp, float3(0., -1., 0.), 80., z);
                float3 c = lerp(lo, hi, ss(-.5, .8, i.uv.y + rim * .4)) * (.5 + 1.2 * rim) + E * hl * 1.6;
                float al = disc * sat(.03 + rim * rim * rim * .9 + hl);
                float3 v = i.wp - camPos(); float d = length(v);
                float T = exp(-sg(z).g * d) * ss(1.2, 3., d);
                c = c * T + fogIn(camPos(), v / d, d, z) * (1. - T);
                al *= lerp(.35, 1., T);
                return float4(min(max(c * al, 0.), 20.) * _AG_Time.y, al);
            #elif defined(AG_K1) || defined(AG_K4)
                float r = dot(i.uv, i.uv);
              #if defined(AG_K1)
                float k = 7.;
              #else
                float k = 3.2;
              #endif
                return float4(min(i.col.rgb * exp(-r * k) * (1. - ss(.7, 1., r)), 10.) * _AG_Time.y, 0.);
            #elif defined(AG_K5)
                float r = length(i.uv);
                float core = ss(i.pr.x * .35, 0., r) * 4.;
                float halo = exp(-r * r * 5.) * (1. - ss(.7, 1., r));
                return float4(min(i.col.rgb * (halo + core), 20.) * _AG_Time.y, 0.);
            #elif defined(AG_K3)
                float life = i.pr.x;
                float n1 = tex2Dlod(_AG_Detail, float4(i.uv * .25 + i.pr.y * 7. + float2(0., life * .3), 0., 2.)).a;
                float r = length(i.uv) * (.85 + .3 * n1);
                float disc = 1. - ss(.45, 1., r);
                float al = disc * pow(1. - life, 1.4) * .75 * ss(0., .05, life);
                float3 base = float3(.025, .022, .02) * (.6 + .8 * n1);
                float3 lit = (ventsAt(i.wp, normalize(camPos() - i.wp)) * .12 + lampE(i.wp) * .4 + amb(i.wp, float3(0., 1., 0.), 1., 0.) * .5) * base * 3.;
                float3 hot = float3(1., .3, .05) * exp(-life * 16.) * 1.2 * disc;
                float3 c = (base + lit) * al + hot * (1. - life);
                float3 v = i.wp - camPos(); float d = length(v);
                float3 T = exp(-sg(0.) * d);
                c = c * T + fogIn(camPos(), v / d, d, 0.) * (1. - T.g) * al;
                return float4(min(max(c, 0.), 20.) * _AG_Time.y, al * T.g);
            #else
                // tentacles
                float edge = 1. - abs(i.uv.x);
                return float4(min(i.col.rgb * edge, 10.) * _AG_Time.y, 0.);
            #endif
            }
            ENDCG
        }
    }
}
