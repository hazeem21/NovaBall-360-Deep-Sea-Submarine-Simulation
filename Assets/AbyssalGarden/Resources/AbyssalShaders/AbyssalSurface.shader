// The sea surface of the Abyssal world (AbyssalWorld > Draw Water Surface).
//  - A wave mesh that follows the camera: fine close by, coarse far away, with rolling swell (Gerstner waves).
//  - SEEN FROM BELOW: Snell's window, the refracted sky and sun, and the water mirrored outside the window (as before).
//  - SEEN FROM ABOVE: tropical water whose colour comes from the REAL depth of the Abyssal seabed under each point
//    (the seabed map AbyssalWorld builds from the terrain): light turquoise where it is shallow, bright aqua in
//    between, deep ocean blue over deep water. Shallow water is see-through, so the seabed shows; the sky is
//    reflected (more at a slant), the sun glints, and foam gathers where the water is very shallow.
// Colours, depths, clarity and waves are set on AbyssalWorld ("Sea Surface" in its Inspector).
Shader "Abyssal/Surface"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Geometry+50" }
        // pass 0: the sea surface
        Pass
        {
            Cull Off ZWrite On
            Blend One OneMinusSrcAlpha   // premultiplied: from below it is opaque, from above shallow water lets the seabed through
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "AbyssalCommon.cginc"

            // set by AbyssalWorld (colours linear, depths and lengths in WORLD metres)
            float4 _AG_SurfShallow, _AG_SurfMid, _AG_SurfDeep;
            float4 _AG_SurfDepths;    // x: aqua depth, y: deep-blue depth, z: clarity (m you see through), w: colour strength
            float4 _AG_SurfWave;      // x: wave height, y: wavelength, z: speed, w: shore foam
            float4 _AG_SurfGrid;      // x: cells per side, y: radius (design units)
            sampler2D _AG_SeabedMap;  // seabed depth below the surface (design units), over the ground map's area
                        samplerCUBE _AG_SkyCube;   // the scene's skybox
            float4 _AG_SkyParams;      // x: rotation, y: brightness, z: reflection strength, w: 1 = sky found

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wp : TEXCOORD0;        // design space, on the waves
                float3 wn : TEXCOORD1;        // wave normal (up, world)
                float crest : TEXCOORD2;      // wave height -1..1
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // One Gerstner wave in world metres: dir, steepness, wavelength. Adds the slope to t / b for the normal.
            float3 gerstner(float2 dir, float steep, float len, float2 p, float time, inout float3 t, inout float3 b)
            {
                float k = AG_TAU / max(len, .01);
                float c = sqrt(9.8 / k);
                float2 d = normalize(dir);
                float f = k * (dot(d, p) - c * time);
                float a = steep / k;
                float s = sin(f), co = cos(f);
                t += float3(-d.x * d.x * steep * s, d.x * steep * co, -d.x * d.y * steep * s);
                b += float3(-d.x * d.y * steep * s, d.y * steep * co, -d.y * d.y * steep * s);
                return float3(d.x * a * co, a * s, d.y * a * co);
            }

            // The swell at a world position (metres), faded out far away (where it would only shimmer).
            float3 waves(float2 p, float fade, out float3 n)
            {
                float3 t = float3(1, 0, 0), b = float3(0, 0, 1);
                float H = _AG_SurfWave.x * fade, L = max(_AG_SurfWave.y, 1.), T = agT() * _AG_SurfWave.z;
                // steepness from the wanted height: a = steep / k  ->  steep = a * k
                float st = H * .5 * AG_TAU / L;
                float3 o = gerstner(float2(1., .3), st, L, p, T, t, b)
                         + gerstner(float2(.4, 1.), st * .7, L * .61, p, T, t, b)
                         + gerstner(float2(-.7, .6), st * .45, L * .37, p, T, t, b)
                         + gerstner(float2(.9, -.5), st * .3, L * .23, p, T, t, b);
                n = normalize(cross(b, t));
                return o;
            }

            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                v2f o;
                AG_STEREO_INSTANCE(iid);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                // A grid of cells x cells quads; cell corners squeezed towards the camera (fine near, coarse far).
                static const uint2 CORNER[6] = { uint2(0, 0), uint2(1, 0), uint2(0, 1), uint2(0, 1), uint2(1, 0), uint2(1, 1) };
                uint cells = (uint)max(_AG_SurfGrid.x, 1.);
                uint q = vid / 6u;
                uint2 c = uint2(q % cells, q / cells) + CORNER[vid % 6u];
                float2 u = float2(c) / cells * 2. - 1.;                     // -1..1
                float2 g = sign(u) * pow(abs(u), 2.4) * _AG_SurfGrid.y;     // design units from the camera
                float S = agS();
                float snap = 1. / S;                                        // move the grid in 1 m steps (no swimming)
                float2 centre = floor(camPos().xz / snap) * snap;
                float2 base = centre + g;                                    // design xz

                float dist = length(g) * S;                                  // metres from the camera
                float fade = ss(600., 150., dist);                          // no swell far away, where the cells are big
                float3 n;
                float3 off = waves(base * S, fade, n);
                o.wp = float3(base.x, 0., base.y) + off / S;
                o.wn = n;
                o.crest = off.y / max(_AG_SurfWave.x * .5, .01);
                o.pos = agClip(o.wp);
                return o;
            }

            // Seabed depth under a point, in WORLD metres (very deep outside the map: the open ocean).
            float seabedDepth(float2 xz)
            {
                float2 uv = (xz - _AG_MapST.xy) * _AG_MapST.zw;
                if (any(uv < 0.) || any(uv > 1.)) return 1e4;
                return tex2Dlod(_AG_SeabedMap, float4(uv, 0., 0.)).r * agS();
            }

            // The sky seen in the water: the scene's sky (reflection probe), or a tropical sky gradient if there is none.
            float3 skyColour(float3 r)
            {
                if (_AG_SkyParams.w > .5)
                {
                    float sn = sin(_AG_SkyParams.x), cs = cos(_AG_SkyParams.x);
                    float3 q = float3(cs * r.x + sn * r.z, r.y, cs * r.z - sn * r.x);
                    return texCUBElod(_AG_SkyCube, float4(q, 0.)).rgb * _AG_SkyParams.y;
                }
                float3 grad = lerp(float3(.78, .88, .96), float3(.30, .58, .92), sat(r.y * 1.6));
                half4 probe = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, r, 1.);
                float3 p = DecodeHDR(probe, unity_SpecCube0_HDR);
                return lerp(grad, p, sat(dot(p, float3(.3, .6, .1)) * 20.));
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(dryClip(i.wp));   // no sea inside the submarine cabin or a dry room (OceanCabinMask / OceanDryZones)
                float3 v = i.wp - camPos(); float d = length(v); float3 V = v / d;
                float fl = ss(260., 60., d);
                float2 s = (tex2D(_AG_Water, i.wp.xz / 13.).ba + tex2D(_AG_Water, i.wp.zx / 4.7 + .2).ba * .7 + tex2D(_AG_Water, i.wp.xz / 37. + .6).ba * .8) * fl;

                if (camPos().y <= 0.)
                {
                    // ================= FROM BELOW (as before, now with the swell in the normal) =================
                    float3 n = normalize(float3(-s.x * .8 - i.wn.x, -1., -s.y * .8 - i.wn.z));
                    float ci = sat(dot(V, -n));
                    float k = 1. - 1.769 * (1. - ci * ci);
                    float win = ss(0., .22, k);
                    float3 rr = refract(V, n, 1.33);
                    float sd = max(dot(rr, _AG_Sun.xyz), 0.);
                    float fr = pow(1. - sqrt(max(k, 0.)), 5.);
                    float3 sky = (float3(.30, .78, 1.) * 1.3 * clamp(1. + 3.8 * (s.x * .6 - s.y * .8), .25, 3.) + float3(1., .95, .85) * (pow(sd, 60.) * 1.3 + pow(sd, 500.) * 12.)) * (1. - fr) * (1. - _AG_SunFade);
                    float z = zone(i.wp);
                    float3 R = reflect(V, n);
                    float3 refl = fogIn(i.wp + float3(0., -.01, 0.), R, 300., z) * 1.15;
                    float3 c = lerp(refl, sky, win);
                    return fin(fog(c, i.wp, z));
                }

                // ================= FROM ABOVE: tropical water, coloured by the real depth below =================
                float3 wn;
                waves(i.wp.xz * agS(), ss(600., 150., d * agS()), wn);   // the swell's slope per pixel (crisp highlights)
                float rip = lerp(.5, .12, _AG_SkyParams.z);
                float3 n = normalize(float3(wn.x + s.x * rip, wn.y, wn.z + s.y * rip));
                float depth = seabedDepth(i.wp.xz);                      // metres of water under this point

                // light turquoise (cetek) -> bright aqua -> deep ocean blue, overlapping smooth ramps (no bands)
                float3 col = lerp(_AG_SurfShallow.rgb, _AG_SurfMid.rgb, ss(0., max(_AG_SurfDepths.x, .01), depth));
                col = lerp(col, _AG_SurfDeep.rgb, ss(_AG_SurfDepths.x * .5, max(_AG_SurfDepths.y, _AG_SurfDepths.x + .01), depth));
                float sunUp = sat(_AG_Sun.y);
                col *= (.45 + .75 * sunUp) * _AG_SurfDepths.w;

                // How much of the seabed shows: the light goes down and back up, longer at a slant.
                float path = depth / max(-V.y, .2) + depth;
                float seen = exp(-path / max(_AG_SurfDepths.z, .1));
                float body = 1. - seen * .85;                             // even the clearest shallows keep a little tint

                // sky reflection (Fresnel: little straight down, most at a slant) and the sun's glint
                float NdV = sat(dot(-V, n));
                float F = .02 + .98 * pow(1. - NdV, 5.);
                F = lerp(F, 1., _AG_SkyParams.z);
                float3 R = reflect(V, n); R.y = abs(R.y);
                float3 refl = skyColour(R);
                float glint = pow(sat(dot(R, _AG_Sun.xyz)), 900.) * 30. + pow(sat(dot(R, _AG_Sun.xyz)), 90.) * .6;
                float3 sunCol = float3(1., .96, .88) * sunUp;

                // foam: on the very shallow water (shore, reef tops) and a little on the highest crests
                float shore = (1. - ss(0., 1.5, depth)) * sat(.5 + (s.x - s.y) * 3. + sin(agT() * 1.4 + depth * 5.) * .3);
                float crestFoam = ss(.75, 1., i.crest) * .35;
                float foam = sat((shore + crestFoam) * _AG_SurfWave.w);

                // premultiplied colour: what the water adds; alpha: how much of the seabed behind it is covered
                float a = body * (1. - F);
                float3 c = col * a + refl * F + sunCol * glint;
                c = lerp(c, float3(.95, .98, 1.) * (.5 + .5 * sunUp), foam);
                a = sat(lerp(a + F, 1., foam));
                return float4(clamp(c, 0., 40.) * _AG_Time.y, a);
            }
            ENDCG
        }
    }
}
