
// Shared underwater lighting for every Abyssal Garden shader. The shading model is the original's (sunlight that
// fades with depth, analytic in-scattering fog, caustics, skylight volume), extended with a second absorption
// layer below 60 m so the light dies away through the twilight zone into the midnight dark, plus the diver's
// headlamp and the glow of hydrothermal vents. Everything is self-lit, so it works in URP and the built-in pipeline.
#ifndef ABYSSAL_COMMON_INCLUDED
#define ABYSSAL_COMMON_INCLUDED

#include "UnityCG.cginc"

// ---- globals written by OceanAtmosphere for every camera
float4 _AG_Sun;
float4 _AG_Time;
float4 _AG_Sigma;
float4 _AG_WaterCol;
float4 _AG_KDeep;
float4 _AG_Deep;
float4 _AG_Far;
float4 _AG_Lamp;
float4 _AG_LampDir;
float4 _AG_LampCol;
float4 _AG_Lamp2, _AG_LampDir2, _AG_LampCol2;
float4 _AG_Flood;
float4 _AG_FloodCol;
float _AG_BeamScale;
float4x4 _OceanCabinWorldToLocal;
float4 _OceanCabinHalfSize;
float _OceanCabinEnabled;
#define AG_MAX_DRY_BOXES 32       // must match OceanDryZones.MaxBoxes
float4x4 _OceanDryBoxes[AG_MAX_DRY_BOXES];
int _OceanDryBoxCount;
float _AG_ClipAboveWater;   // 1: draw nothing above the sea surface (the host project draws the surface and the sky)
float _AG_SunFade;         // 0: full sunlight, 1: none left (OceanAtmosphere.cs, from the camera's depth)
float4 _AG_VolMin;
float4 _AG_VolInv;
float4 _AG_MapST;
float4 _AG_Vents[8];
int _AG_VentCount;
float4 _AG_CamFwd, _AG_CamRight, _AG_CamUp;
// World Scale (AbyssalWorldSettings): the world is shaded in DESIGN space (the original sizes) and drawn at
// Scale times that size, moved to where the Abyssal World object stands:
// world = design * agS() + _AG_Origin (AbyssalWorld.cs sets _AG_Origin = its position). Lamps and the submarine cabin stay in world space.
float _AG_Scale;
float4 _AG_Origin;
float agS() { return _AG_Scale > 0. ? _AG_Scale : 1.; }
float3 agW(float3 designPos) { return designPos * agS() + _AG_Origin.xyz; }   // design -> world
float3 agD(float3 worldPos) { return (worldPos - _AG_Origin.xyz) / agS(); }   // world -> design
float4 agClip(float3 designPos) { return mul(UNITY_MATRIX_VP, float4(agW(designPos), 1.)); }

sampler2D _AG_Detail;
sampler2D _AG_Water;
sampler2D _AG_GroundMap;
sampler3D _AG_Vol;

#define KD float3(.056, .0245, .0170)
#define KDZ float3(.034, .023, .018)
#define KDF float3(.043, .045, .042)
#define PCOL float3(.58, .66, .98)
#define SUNC float3(1.7, 1.6, 1.45)
#define PSIG float3(.034, .026, .022)
#define AG_TAU 6.2831853

float sat(float x) { return saturate(x); }
float ss(float a, float b, float x)
{
    float t = saturate((x - a) / (b - a));
    return t * t * (3. - 2. * t);
}
float hs(float x) { return frac(sin(x * 127.1) * 43758.5453); }
// Creature hash (whole-number maths): AbyssalCreatureColliders.cs gets exactly the same numbers on the CPU,
// so the invisible physics bodies sit exactly where the creatures are drawn.
float hc(float x, uint k)
{
    uint u = asuint(x) + k * 0x9E3779B9u;
    u ^= u >> 16; u *= 0x7feb352du; u ^= u >> 15; u *= 0x846ca68bu; u ^= u >> 16;
    return (u >> 8) * (1.0 / 16777216.0);
}
float ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(.06711056, .00583715)))); }
float3 qrot(float4 q, float3 v)
{
    return v + 2. * cross(q.xyz, cross(q.xyz, v) + q.w * v);
}
float3 camPos() { return agD(_WorldSpaceCameraPos.xyz); }   // the camera in design space
float agT() { return _AG_Time.x; }

float3 kd(float z) { return lerp(KD, KDZ, z); }
float3 sg(float z) { return lerp(_AG_Sigma.rgb, PSIG, z); }
float deepD(float y) { return max(_AG_Deep.x - y, 0.); }
float3 deepAtt(float y) { return exp(-_AG_KDeep.rgb * deepD(y)) * (1. - _AG_SunFade); }

float4 vol(float3 p)
{
    float3 uvw = (p - _AG_VolMin.xyz) * _AG_VolInv.xyz;
    float4 v = tex3Dlod(_AG_Vol, float4(saturate(uvw), 0.));
    return lerp(float4(1., 1., 0., 0.), v, step(0., uvw.y));
}

float4 gmap(float2 xz)
{
    return tex2Dlod(_AG_GroundMap, float4((xz - _AG_MapST.xy) * _AG_MapST.zw, 0., 0.));
}

float zone(float3 p) { return lerp(_AG_Sun.w, gmap(p.xz).b, .2); }

float3 sunE(float y, float z)
{
    return SUNC * exp(kd(z) * (min(y, 0.) / _AG_Sun.y))
        * deepAtt(y) * (.5 + .5 * sat(-y / 30.));
}

float3 amb(float3 p, float3 n, float sky, float z)
{
    float up = n.y * .5 + .5;

    return (lerp(float3(.22, .60, .80), float3(.34, .56, .82), z)
        * exp(kd(z) * min(p.y, 0.) * 1.2)
        * (.3 + .7 * sky)
        * (.24 + .76 * up * up)
        * 1.3
        * (.55 + .45 * sat(-p.y / 30.))
        + float3(.003, .010, .016))
        * deepAtt(p.y)
        + _AG_Deep.y * float3(.10, .25, .55) * (.4 + .6 * up);
}

float3 side(float3 p, float3 n, float open, float z)
{
    return lerp(_AG_WaterCol.rgb, PCOL, z)
        * exp(kd(z) * min(p.y, 0.))
        * deepAtt(p.y)
        * open
        * (1. - abs(n.y))
        * .7;
}

// soft sun shadow from the skylight volume
float shadowV(float3 p)
{
    return lerp(.22, 1., ss(.15, .85, vol(p + _AG_Sun.xyz * 1.5).g));
}

// ---- caustics
float2 cuv(float3 p)
{
    return p.xz - _AG_Sun.xz * (p.y / _AG_Sun.y);
}

float3 caus(float3 p, float d)
{
    float2 q = cuv(p);
    float2 o = float2(.004, .0025);

    float3 a = float3(
        tex2D(_AG_Water, q / 3.3 + o).r,
        tex2D(_AG_Water, q / 3.3).r,
        tex2D(_AG_Water, q / 3.3 - o).r
    );

    float b = tex2D(_AG_Water, q.yx / 6.9 + .37).r;

    float3 c = min(pow(max(a, 1e-5), 2.3) * 5. * (.45 + b * 1.3), 4.);

    return lerp(c, .33, max(ss(35., 100., d), ss(-55., -110., p.y)));
}

float caus2(float3 p, float d)
{
    float2 q = cuv(p);

    float c = min(
        pow(max(tex2D(_AG_Water, q / 4.1).r, 1e-5), 1.4)
        * 2.6
        * (.45 + tex2D(_AG_Water, q.yx / 6.9 + .37).r * 1.3),
        2.6
    );

    return lerp(c, .33, max(ss(35., 100., d), ss(-55., -110., p.y)));
}

// ---- in-scattered light
float3 segInt(float3 c0, float3 r, float L)
{
    float3 rr = (step(0., r) * 2. - 1.) * max(abs(r), 1e-4);
    return exp(-c0) * (1. - exp(-rr * L)) / rr;
}

float3 fogIn(float3 ro, float3 rd, float d, float z)
{
    float3 k = lerp(KD, KDF, z);
    float3 s = sg(z);

    float y0 = min(ro.y, 0.);
    float3 c0 = k * (-y0) + _AG_KDeep.rgb * deepD(y0);

    float3 sSh = -k * rd.y;
    float3 sDp = sSh - _AG_KDeep.rgb * rd.y;

    float deep0 = step(y0, _AG_Deep.x);
    float ry = abs(rd.y) > 1e-5 ? rd.y : 1e-5;

    float tc = (_AG_Deep.x - y0) / ry;
    float tA = (tc > 0. && tc < d) ? tc : d;

    float3 sA = lerp(sSh, sDp, deep0);
    float3 sB = lerp(sDp, sSh, deep0);

    float3 I = segInt(c0, s + sA, tA);
    I += segInt(c0 + (s + sA) * tA, s + sB, max(d - tA, 0.));

    float mu = max(dot(rd, _AG_Sun.xyz), 0.);
    float m2 = mu * mu;

    return lerp(_AG_WaterCol.rgb, PCOL, z)
        * s * I * (1.22 + .3 * m2 * m2) * (1. - _AG_SunFade)
        + _AG_Deep.y * float3(.02, .06, .14) * (1. - exp(-s * d));
}

// A camera ABOVE the sea (the helicopter, an aerial view) looks through air first: the water only starts where
// the view ray goes through the surface. Moves ro to that point and shortens d to the part under water.
void waterPath(inout float3 ro, float3 rd, inout float d)
{
    if (ro.y <= 0.) return;                          // underwater: all of it is water
    float t0 = rd.y < -1e-5 ? ro.y / -rd.y : d;      // where the ray enters the sea
    t0 = min(t0, d);
    ro += rd * t0;
    d = max(d - t0, 1e-3);
}

float3 fog(float3 c, float3 wp, float z)
{
    float3 ro = camPos();
    float3 v = wp - ro;
    float d = max(length(v), 1e-3);
    float3 rd = v / d;
    waterPath(ro, rd, d);

    float3 ins = fogIn(ro, rd, d, z)
        * (.58 + .42 * vol(ro + rd * min(d, 150.)).g);

    return c * exp(-sg(z) * d) * ss(_AG_Far.y, _AG_Far.x, d) + ins;
}

float3 fogT(float3 wp, float z)
{
    float3 ro = camPos();
    float3 v = wp - ro;
    float d = max(length(v), 1e-3);
    waterPath(ro, v / d, d);
    return exp(-sg(z) * d) * ss(_AG_Far.y, _AG_Far.x, d);
}

// ---- lamps
float3 spotE(float3 p, float4 lamp, float4 dir, float4 col)
{
    if (lamp.w <= 0.) return 0.;

    float3 lv = lamp.xyz - agW(p);   // lamps are in world space
    float ld = length(lv) + 1e-3;
    float3 L = lv / ld;

    float cone = ss(dir.w, lerp(dir.w, 1., .45), dot(-L, dir.xyz));
    float nearSoft = saturate(.25 + ld * .375);
    float range = col.w > 0. ? ss(col.w, col.w * .8, ld) : 1.;

    return lamp.w * cone * nearSoft * range
        * exp(-_AG_Sigma.rgb * ld * .7)
        / (1. + ld * ld * .006)
        * col.rgb;
}

float3 floodE(float3 p)
{
    if (_AG_Flood.w <= 0.) return 0.;

    float ld = length(_AG_Flood.xyz - agW(p)) + 1e-3;
    float range = _AG_FloodCol.w > 0.
        ? ss(_AG_FloodCol.w, _AG_FloodCol.w * .5, ld)
        : 1.;

    return _AG_Flood.w * saturate(.3 + ld * .25)
        * range
        * exp(-_AG_Sigma.rgb * ld * .7)
        / (1. + ld * ld * .03)
        * _AG_FloodCol.rgb;
}

float3 lampE(float3 p)
{
    return spotE(p, _AG_Lamp, _AG_LampDir, _AG_LampCol)
        + spotE(p, _AG_Lamp2, _AG_LampDir2, _AG_LampCol2)
        + floodE(p);
}

void lampTerm(float3 e, float3 L, float3 n, float3 V,
    float gloss, inout float3 E, inout float3 spec)
{
    float ndl = sat(dot(n, L));

    E += e * ndl;

    spec += e * pow(
        sat(dot(n, normalize(L + V))),
        lerp(12., 70., gloss)
    ) * (.15 + gloss) * ndl;
}

float3 lampAt(float3 p, float3 n, float3 V, float gloss, out float3 spec)
{
    spec = 0.;
    float3 E = 0.;

    if (_AG_Lamp.w > 0.)
        lampTerm(spotE(p, _AG_Lamp, _AG_LampDir, _AG_LampCol),
            normalize(_AG_Lamp.xyz - agW(p)), n, V, gloss, E, spec);

    if (_AG_Lamp2.w > 0.)
        lampTerm(spotE(p, _AG_Lamp2, _AG_LampDir2, _AG_LampCol2),
            normalize(_AG_Lamp2.xyz - agW(p)), n, V, gloss, E, spec);

    if (_AG_Flood.w > 0.)
        lampTerm(floodE(p), normalize(_AG_Flood.xyz - agW(p)),
            n, V, gloss * .5, E, spec);

    return E;
}

// ---- clipping: inside the submarine cabin and the dry rooms (no sea-level cut)
// Negative inside the submarine cabin (OceanCabinMask.cs) or a dry room (OceanDryZones.cs).
// The sea surface uses this one: it must never be drawn inside the cockpit, but its wave crests sit above y = 0.
float dryClip(float3 wp)
{
    float water = 1e5;

    // Kelp / rock inside the rooms of a building (OceanDryZones.cs, e.g. the ManaOne research centre)
    float3 w = agW(wp);
    int dryCount = min(_OceanDryBoxCount, AG_MAX_DRY_BOXES);
    [loop] for (int d = 0; d < dryCount; d++)
    {
        float3 b = abs(mul(_OceanDryBoxes[d], float4(w, 1.)).xyz);
        water = min(water, max(b.x, max(b.y, b.z)) - 1.);
    }

    if (_OceanCabinEnabled < .5) return water;

    float3 l = mul(_OceanCabinWorldToLocal, float4(w, 1.)).xyz
        / max(_OceanCabinHalfSize.xyz, 1e-3);

    return min(length(l) - 1., water);
}

// ---- clipping: inside the submarine cabin, and (optionally) above the sea surface
// Every Abyssal shader feeds this into SV_ClipDistance0, so a negative value hides that part.
float cabinClip(float3 wp)
{
    // Rock / plants poking out of the sea: the underwater lighting can't draw them in the open air
    // (they would show as a flat blue band on the horizon), so they are cut off at the water line.
    float water = _AG_ClipAboveWater > .5 ? -wp.y * agS() + .02 : 1e5;

    return min(dryClip(wp), water);
}

// ---- hydrothermal vents
float3 ventsAt(float3 p, float3 n)
{
    float3 acc = 0.;

    [loop]
    for (int i = 0; i < _AG_VentCount; i++)
    {
        float4 v = _AG_Vents[i];
        float3 d = v.xyz - p;
        float l2 = dot(d, d);

        acc += v.w
            * (sat(dot(n, d * rsqrt(l2 + 1e-4))) * .8 + .2)
            / (1. + l2 * .02)
            * ss(4900., 900., l2);
    }

    return acc * float3(1., .42, .12);
}

float4 fin(float3 c)
{
    return float4(clamp(c, 0., 40.) * _AG_Time.y, 1.);
}

// ============================================================
// PHASE 6: VR SINGLE-PASS INSTANCED STEREO SUPPORT
// ============================================================

// In single-pass instanced VR (Quest Link / PC VR) URP draws every call twice as many times: even instances are
// the left eye, odd ones the right eye. Every Abyssal vertex shader starts with AG_STEREO_INSTANCE(iid) (which eye,
// and the real instance number), writes UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o) so the copy lands in that eye,
// and every fragment shader starts with UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i) so the camera position used
// for lighting and fog is the right eye's. (Quest standalone uses multiview: the eye comes from the view id.)
#if defined(UNITY_STEREO_INSTANCING_ENABLED)
    #define AG_STEREO_INSTANCE(iid) unity_StereoEyeIndex = (iid) & 1u; iid = (iid) >> 1u;
#else
    #define AG_STEREO_INSTANCE(iid)
#endif

// Camera ray through a full-screen-triangle point (clip xy).
// Uses per-eye inverse projection in VR.
float3 agViewRay(float2 clip)
{
    float2 n = float2(clip.x, clip.y * _ProjectionParams.x);

#if defined(UNITY_STEREO_INSTANCING_ENABLED)
    float4 v = mul(unity_CameraInvProjection, float4(n, -1., 1.));
    float3 r = v.xyz / v.w;

    return mul((float3x3)unity_MatrixInvV, r / -r.z);
#else
    return _AG_CamFwd.xyz
        + _AG_CamRight.xyz * n.x * _AG_CamRight.w
        + _AG_CamUp.xyz * n.y * _AG_CamFwd.w;
#endif
}

// ---- creature paths
void fishFrame(float4 a, float4 b, float t,
    out float3 P, out float3 T, out float3 S,
    out float3 U, out float3 h)
{
    float s = b.x;

    h = float3(hc(s, 0u), hc(s, 1u), hc(s, 2u));

    float R = a.w;

    float ta = t * b.y + b.w * 6.3 + (h.x - .5) * (26. / R);
    float ph = b.w * 17.;

    P = a.xyz + float3(
        R * cos(ta),
        2.2 * sin(3. * ta + ph),
        R * .6 * sin(ta)
    );

    T = normalize(float3(
        -R * sin(ta),
        6.6 * cos(3. * ta + ph),
        R * .6 * cos(ta)
    )) * sign(b.y);

    S = normalize(cross(float3(0., 1., 0.), T));
    U = cross(T, S);

    P += S * ((h.y - .5) * 5. + sin(t * .6 + s * 40.) * .5)
        + U * ((h.z - .5) * 3.2 + cos(t * .5 + s * 31.) * .4);
}

void jellyFrame(float4 a, float4 b, float t,
    out float3 P, out float pulse)
{
    float s = b.x;

    float ph = t * (.55 + .35 * hc(s, 3u)) + s * 40.;

    pulse = pow(.5 + .5 * sin(ph), 3.);

    P = a.xyz + float3(
        sin(t * .021 * b.y + s * 7.) * 9.,
        sin(t * .043 + s * 3.) * 2.5 + .35 * sin(ph - 1.2) * a.w,
        cos(t * .017 * b.y + s * 11.) * 9.
    );
}

// hue 0 red, .15 orange, .35 green, .5 cyan, .65 blue, .78 violet, .9 magenta
float3 jellyCol(float hue)
{
    float3 c = saturate(
        abs(frac(hue + float3(1., 2. / 3., 1. / 3.)) * 6. - 3.) - 1.
    );

    return lerp(1., c, .78);
}

#endif
