// Terrain (MeshRenderer) and every instanced solid: rocks, set pieces, sponges, coral, and the deep-sea growths.
Shader "Abyssal/Solid"
{
    Properties
    {
        _Mat ("Material id (terrain)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        CGINCLUDE
        #pragma target 4.5
        #include "AbyssalCommon.cginc"
        float _Mat;
        #ifdef AG_INSTANCED
        StructuredBuffer<float4> _AG_Inst;
        int _AG_Base; int _AG_Stride;
        #endif

        struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; uint iid : SV_InstanceID; };
        struct v2f
        {
            float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float3 op : TEXCOORD2; float3 on : TEXCOORD3;
            nointerpolation float4 m : TEXCOORD4; nointerpolation float4 q : TEXCOORD5; float3 ao : TEXCOORD6;
            UNITY_VERTEX_OUTPUT_STEREO   // VR: which eye (texture array slice) this copy is drawn into
            float cabin : SV_ClipDistance0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            AG_STEREO_INSTANCE(v.iid);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 w;
        #ifdef AG_INSTANCED
            uint k = (uint)(_AG_Base + (int)v.iid * _AG_Stride) * 3u;
            float4 A = _AG_Inst[k], B = _AG_Inst[k + 1], C = _AG_Inst[k + 2];
            float sc = A.w;
            // small rocks and pebbles shrink away instead of popping out
            if (C.x < 1.5 && C.z > 1.5) sc *= 1. - ss(C.z * .7, C.z, distance(A.xyz, camPos()) / _AG_Time.z);
            if (C.x > 10.5 && C.z > 1.5) sc *= 1. - ss(C.z * .7, C.z, distance(A.xyz, camPos()) / _AG_Time.z);
            w = A.xyz + qrot(B, v.vertex.xyz * sc);
            w.y += sin(_AG_Time.x * .3 + C.y * 40.) * C.w;
            o.n = qrot(B, v.normal); o.op = v.vertex.xyz * A.w + C.y * 37.; o.on = v.normal; o.m = C; o.q = B; o.ao = float3(v.uv.x, 1., 1.);
        #else
            w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.)).xyz / agS();   // terrain object is scaled: back to design space
            float3 nn = UnityObjectToWorldNormal(v.normal);
            o.n = nn; o.op = w; o.on = nn; o.m = float4(_Mat, 0., 1., 0.); o.q = float4(0., 0., 0., 1.); o.ao = float3(1., v.color.r, v.color.g);
        #endif
            o.wp = w;
            o.cabin = cabinClip(w);
            o.pos = agClip(w);
            return o;
        }
        ENDCG

        Pass
        {
            Cull [_Cull]
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ AG_INSTANCED

            struct TP { float h; float c; float3 n; };
            TP tri(float3 p, float3 n, float s)
            {
                float3 w = pow(abs(n), 4.); w /= (w.x + w.y + w.z + 1e-5);
                float4 x = tex2D(_AG_Detail, p.zy * s), y = tex2D(_AG_Detail, p.xz * s), z = tex2D(_AG_Detail, p.xy * s);
                TP o;
                o.h = x.b * w.x + y.b * w.y + z.b * w.z;
                o.c = x.a * w.x + y.a * w.y + z.a * w.z;
                float2 a = x.rg * 2. - 1., b = y.rg * 2. - 1., c = z.rg * 2. - 1.;
                o.n = float3(0., a.y, a.x) * w.x + float3(b.x, 0., b.y) * w.y + float3(c.x, c.y, 0.) * w.z;
                return o;
            }

            // No VFACE input: in VR (single-pass instanced) it cannot sit next to the eye-index inputs on D3D.
            // Front or back face is worked out from the surface normal and the view direction instead.
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float facing = dot(i.n, camPos() - i.wp) >= 0. ? 1. : -1.;
                int mat = (int)(i.m.x + .5); float sd = i.m.y; float fl_ = facing > 0. ? 1. : -1.;
                float3 on = normalize(i.on) * fl_; float3 n0 = normalize(i.n) * fl_;
                float dist = length(i.wp - camPos());
                float ts = mat >= 2 ? i.m.z : 1.;
                float y = i.wp.y;
                float deep = ss(-56., -72., y);
                TP A = tri(i.op, on, .1 * ts), B = tri(i.op, on, .43 * ts), C = tri(i.op, on, 1.9 * ts), Fd = tri(i.op, on, 6.7 * ts);
                float fk = ss(10., 1.5, dist) * (mat <= 1 ? 1. : 0.);
                float4 Wd = tex2D(_AG_Detail, float2(i.op.x * .06, (i.op.y + i.op.z) * .7));
                float big = tex2D(_AG_Detail, i.op.xz * .013 + i.op.y * .021).a;
                float big2 = tex2D(_AG_Detail, i.op.zx * .031 + i.op.y * .043 + .37).a;
                float4 sk = tex2D(_AG_Detail, float2((i.op.x + i.op.z) * .33, i.op.y * .035));
                float4 sk2 = tex2D(_AG_Detail, float2((i.op.x - i.op.z) * 1.1, i.op.y * .11));
                float4 gm = gmap(i.wp.xz);
                float3 ca = caus(i.wp, dist);
                float hgt = A.h * .5 + B.h * .35 + C.h * .15;
                float bump = 1.7, gloss = .1, vao = 1., flu = 0., sgro = 0.;
                float3 alb = 0., emi = 0.;
                float flt = ss(.72, .93, n0.y);
                float tfr = sat(i.ao.x);
                if (mat <= 1)
                {
                    // layered rock: grey / olive / brown beds, warm encrustation patches, algae on up-facing parts
                    float st = i.op.y * .55 + A.h * 1.6 + big * 5. + big2 * 3.;
                    float bed = hs(floor(st)); float sf = frac(st);
                    alb = lerp(float3(.11, .12, .13), float3(.33, .30, .25), sat(A.c * 1.5 - .25));
                    alb = lerp(alb, lerp(float3(.26, .19, .10), float3(.20, .22, .14), bed), ss(.42, .66, big) * .7);
                    alb *= lerp(.72, 1.15, bed) * (1. - .45 * ss(.12, .0, sf) * (1. - abs(on.y)));
                    float enc = ss(.46, .6, big2 * .6 + B.c * .5) * ss(.3, .6, hgt) * (1. - deep);
                    alb = lerp(alb, lerp(float3(.34, .07, .10), float3(.40, .25, .07), ss(.45, .6, A.c)) * (.5 + .8 * B.h), enc * .75);
                    alb = lerp(alb, float3(.50, .50, .46) * (.5 + .7 * C.h), ss(.60, .70, B.c * .6 + C.c * .5) * .5);
                    float alg = ss(-.1, .6, n0.y) * ss(.3, .52, B.c * .55 + big * .5) * (1. - deep);
                    alb = lerp(alb, float3(.035, .14, .07), alg * .8);
                    alb *= (.22 + 1.3 * hgt) * lerp(1., .62 + .76 * Fd.h, fk);
                    sgro = -ss(.14, .0, sf) * (1. - abs(on.y)) * 1.2;
                    if (mat == 0)
                    {
                        alb = lerp(alb, float3(.13, .15, .14) * (.55 + .6 * B.h), flt * gm.a * .7 * (1. - deep));
                        float mg = flt * sat(gm.r * 1.5 - .45 + (B.c - .5) * 1.6) * ss(.35, .6, A.h) * ss(-34., -40., y) * (1. - deep);
                        alb = lerp(alb, float3(.20, .02, .12) * (.4 + .9 * B.h), mg * .8);
                        flu = mg * .35;
                        alb = lerp(alb, alb * float3(.85, .8, 1.4) + float3(.015, .0, .05), gm.b * .8);
                        // tropical bay: white-golden sand (rock stays on steep faces)
                        float3 sandC = lerp(float3(.78, .68, .48), float3(.95, .88, .70), B.h) * (.82 + .3 * C.h);
                        float bs = gm.g * lerp(.35, 1., flt);
                        alb = lerp(alb, sandC, bs);
                        bump *= 1. - .6 * gm.g;
                    }
                    // the deep: cold grey-blue stone, dark basaltic walls, pale ooze on flat ground, glowing veins in the trench
                    if (deep > 0.)
                    {
                        float mid = ss(-150., -190., y), aby = ss(-300., -330., y), had = ss(-425., -445., y);
                        float3 dr = lerp(float3(.16, .17, .19), float3(.27, .27, .26), sat(A.c * 1.4 - .2));
                        dr = lerp(dr, dr * float3(.55, .58, .65), mid);
                        dr *= lerp(.75, 1.1, hs(floor(st))) * (.3 + 1.2 * hgt);
                        float ooze = flt * lerp(.35, 1., aby) * ss(.3, .55, B.h + big * .4);
                        dr = lerp(dr, float3(.46, .43, .38) * (.75 + .35 * B.h), ooze * (1. - had * .6));
                        // bacterial mats near the vents
                        float3 vl = ventsAt(i.wp, n0);
                        dr = lerp(dr, float3(.55, .5, .32), sat(dot(vl, 1.) * .8) * flt * .6);
                        alb = lerp(alb, dr, deep);
                        if (had > 0.)
                        {
                            // thin glowing mineral veins along the strata
                            float vein = ss(.03, .0, abs(frac(st * .5) - .5) - .02) * ss(.5, .75, big2) * ss(.3, .6, A.h);
                            float pulse = .6 + .4 * sin(agT() * .7 + big * 20. + i.op.y * .3);
                            emi += lerp(float3(.1, .55, 1.), float3(.8, .25, 1.), big) * vein * had * pulse * .28 * _AG_Deep.z;
                        }
                    }
                }
                else if (mat == 2)
                {
                    // whale fluke: smooth pale stone with dark streaks running along its length
                    alb = lerp(float3(.42, .47, .48), float3(.10, .13, .15), ss(.40, .62, sk.a * .6 + sk2.b * .5)) * (.75 + .3 * B.h);
                    alb = lerp(alb, float3(.60, .64, .62), ss(.62, .75, sk2.a) * .5);
                    gloss = .9; bump = .3;
                }
                else if (mat == 3)
                {
                    alb = lerp(float3(.13, .085, .05), float3(.36, .25, .14), Wd.b) * (.6 + .5 * B.h);
                    float pk = frac(atan2(i.op.z, 2. - i.op.y) * 7.);
                    alb *= .35 + .65 * ss(0., .12, min(pk, 1. - pk));
                    alb = lerp(alb, float3(.08, .22, .16), ss(.5, .7, A.c) * .6);
                    gloss = .2; bump = .7;
                }
                else if (mat == 4)
                {
                    float hue = frac(sd * 7.31);
                    alb = lerp(float3(.60, .17, .08), float3(.64, .35, .10), frac(hue * 3.));
                    if (hue > .75) alb = float3(.44, .18, .42);
                    // deeper sponges are paler: yellow, cream and white
                    alb = lerp(alb, lerp(float3(.62, .55, .32), float3(.7, .68, .6), frac(hue * 5.)), deep);
                    alb *= (.45 + .75 * B.h) * (.7 + .3 * C.h);
                    vao = tfr * tfr; gloss = .2; bump = 1.4; flu = .55;
                }
                else if (mat == 5)
                {
                    float hue = frac(sd * 5.73);
                    alb = lerp(float3(.80, .08, .10), float3(.90, .22, .40), frac(hue * 4.));
                    if (hue > .7) alb = float3(.88, .42, .10);
                    if (hue > .9) alb = float3(.55, .22, .75);
                    // twilight sea fans: orange, gold and white
                    alb = lerp(alb, lerp(float3(.85, .35, .08), float3(.9, .75, .35), frac(hue * 3.)), deep);
                    alb *= (.4 + .8 * B.h) * (.5 + .9 * tfr * tfr);
                    alb = lerp(alb, float3(1., .75, .6), ss(.8, 1., tfr) * .35);
                    emi = alb * .01; flu = .75; gloss = .25; bump = 1.5;
                }
                else if (mat == 6)
                {
                    // glass sponge: a pale silica lattice that glows faintly
                    float lat = max(ss(.08, .0, abs(frac(atan2(i.op.z, i.op.x) * 2.2) - .5) - .35), ss(.06, .0, abs(frac(i.op.y * 4.) - .5) - .38));
                    alb = lerp(float3(.55, .55, .5), float3(.85, .85, .8), lat) * (.7 + .4 * B.h);
                    emi = float3(.25, .5, .7) * (lat * .5 + .1) * tfr * .05 * _AG_Deep.z;
                    gloss = .7; bump = .5; flu = .3;
                }
                else if (mat == 7)
                {
                    // vent chimney: dark sulphide crust, glowing where hot fluid seeps through
                    alb = lerp(float3(.05, .045, .04), float3(.2, .14, .08), ss(.4, .7, A.c)) * (.6 + .7 * B.h);
                    alb = lerp(alb, float3(.45, .35, .15), ss(.6, .75, B.c) * .5); // sulphur stains
                    float crack = ss(.06, .0, abs(B.h - .5)) * ss(.5, 1., tfr) + ss(.93, 1., tfr) * .6;
                    float fl = .7 + .3 * sin(agT() * 3. + sd * 30. + i.op.y * 2.);
                    emi = float3(1., .32, .06) * crack * fl * 2.2;
                    gloss = .3; bump = 1.6;
                }
                else if (mat == 8)
                {
                    // basalt columns, dusted with pale sediment on top
                    alb = lerp(float3(.07, .075, .085), float3(.16, .16, .17), A.c) * (.6 + .6 * B.h);
                    alb = lerp(alb, float3(.36, .34, .3), flt * ss(.3, .6, B.h + .2));
                    gloss = .35; bump = .6;
                }
                else if (mat == 9)
                {
                    // tube-worm tubes: white, chitinous, ringed
                    float ring = ss(.3, .0, abs(frac(i.op.y * 9.) - .5));
                    alb = lerp(float3(.72, .68, .6), float3(.55, .5, .45), ring) * (.6 + .5 * B.h);
                    gloss = .5; bump = .4; vao = .4 + .6 * tfr;
                }
                else if (mat == 10)
                {
                    // glowing crystals
                    float hue = frac(sd * 3.7);
                    float3 gc = hue < .5 ? float3(.25, .6, 1.) : hue < .8 ? float3(.7, .3, 1.) : float3(.2, 1., .75);
                    alb = gc * .15 + .05;
                    float pulse = .65 + .35 * sin(agT() * (.6 + hue) + sd * 50.);
                    emi = gc * (.3 + 1.7 * tfr * tfr) * pulse * .9 * _AG_Deep.z;
                    gloss = 1.; bump = .1;
                }
                else
                {
                    // manganese nodules
                    alb = lerp(float3(.04, .035, .03), float3(.12, .09, .06), A.c) * (.7 + .5 * B.h);
                    gloss = .4; bump = 1.;
                }
                float rip = mat == 0 ? flt * gm.a * cos((i.wp.x * .8 + i.wp.z * .35) * 5. + A.c * 9.) * .65 * (1. - deep) : 0.;
                float3 N = normalize(qrot(i.q, normalize(on + (A.n * .85 + B.n * .65 + C.n * .45 * ss(60., 12., dist) + Fd.n * .5 * fk) * bump + float3(.8, sgro, .35) * float3(rip, 1., rip))));
                float3 L = _AG_Sun.xyz; float3 V = normalize(camPos() - i.wp);
                float4 v1 = vol(i.wp + n0 * 1.5), v2 = vol(i.wp + n0 * 4.5);
                float ao = (sat((v1.r - .5) * 8.) * .55 + sat((v2.r - .5) * 2.7) * .45) * vao * ss(.12, .6, hgt);
                ao *= lerp(1., .25 + .75 * i.ao.z, mat == 0 ? 1. : 0.);
                float z = zone(i.wp);
                float sh = shadowV(i.wp + n0 * .35) * (mat == 0 ? i.ao.y : 1.);
                float3 E = sunE(y, z) * sh;
                float ndl = sat(dot(N, L));
                float3 am = (amb(i.wp, N, v1.g, z) + side(i.wp, N, sat((v2.r - .5) * 2.7), z)) * ao;
                float3 dl = E * ndl * (.10 + lerp(.33, ca, ss(.1, .45, dot(n0, L))) * 2.5);
                float3 lsp; float3 ld = lampAt(i.wp, N, V, gloss, lsp);
                float3 vt = ventsAt(i.wp, N);
                float3 c = alb * (dl + am + ld + vt * lerp(1., ao, .5)) + emi + alb * flu * dot(dl + am + ld, float3(.1, .5, .5));
                float3 H = normalize(V + L);
                c += E * (.25 + ca) * pow(sat(dot(N, H)), lerp(10., 70., gloss)) * gloss * ndl * 1.8 + lsp;
                c += (amb(i.wp, reflect(-V, N), v1.g, z) + side(i.wp, reflect(-V, N), sat((v2.r - .5) * 2.7), z)) * ao * (.08 + gloss) * .6 * pow(1. - sat(dot(N, V)), 2.5);
                return fin(fog(c, i.wp, z));
            }
            ENDCG
        }

        // depth for URP's depth prepass / depth texture
        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            Cull [_Cull] ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma multi_compile_local _ AG_INSTANCED
            float4 fragDepth(v2f i) : SV_Target { return 0; }
            ENDCG
        }
        // depth for the built-in pipeline's camera depth texture
        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            Cull [_Cull] ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma multi_compile_local _ AG_INSTANCED
            float4 fragDepth(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
