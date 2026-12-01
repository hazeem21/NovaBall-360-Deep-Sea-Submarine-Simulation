// Post-processing for the built-in render pipeline only (URP uses a Volume with Bloom, ACES and Vignette instead):
// bloom chain, ACES-style tone mapping, a gentle contrast curve, vignette and dithering, as in the original.
Shader "Hidden/Abyssal/Post"
{
    Properties { _MainTex ("Source", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex; float4 _MainTex_TexelSize;
        sampler2D _AG_Bloom;
        float4 _AG_PostParams; // x bloom strength, y vignette
        float3 kar(float3 c) { return c / (1. + max(c.r, max(c.g, c.b))); }
        float4 down(float2 uv) { float2 e = _MainTex_TexelSize.xy; return (tex2D(_MainTex, uv + e * float2(-1, -1)) + tex2D(_MainTex, uv + e * float2(1, -1)) + tex2D(_MainTex, uv + e * float2(-1, 1)) + tex2D(_MainTex, uv + e * float2(1, 1))) * .25; }
        ENDCG
        Pass // 0: prefilter
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { float3 c = min(down(i.uv).rgb, 24.); float l = max(c.r, max(c.g, c.b)); return float4(c * saturate((l - .7) / max(l, 1e-4)), 1.); }
            ENDCG
        }
        Pass // 1: downsample
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return down(i.uv); }
            ENDCG
        }
        Pass // 2: upsample (additive)
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { float2 e = _MainTex_TexelSize.xy * .75; return (tex2D(_MainTex, i.uv + e * float2(-1, -1)) + tex2D(_MainTex, i.uv + e * float2(1, -1)) + tex2D(_MainTex, i.uv + e * float2(-1, 1)) + tex2D(_MainTex, i.uv + e * float2(1, 1))) * .25; }
            ENDCG
        }
        Pass // 3: composite
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float3 tmap(float3 x) { return saturate((x * (2.51 * x + .03)) / (x * (2.43 * x + .59) + .14)); }
            float ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(.06711056, .00583715)))); }
            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float3 bl = tex2D(_AG_Bloom, i.uv).rgb;
                c = lerp(c, bl, .06 * _AG_PostParams.x) + bl * .05 * _AG_PostParams.x;
                float2 q = i.uv - .5;
                c *= 1. - dot(q, q) * _AG_PostParams.y;
                c = tmap(c);
                float l0 = dot(c, float3(.2126, .7152, .0722));
                float l = lerp(l0, l0 * l0 * (3. - 2. * l0), .55);
                c *= l / max(l0, 1e-4);
                c = lerp(float3(l, l, l), c, .93) + float3(.008, .002, 0.);
                float2 px = i.uv * _ScreenParams.xy;
                float n = ign(px) + ign(px + 37.) - 1.;
                #ifndef UNITY_COLORSPACE_GAMMA
                return float4(c + n / 255., 1.);
                #else
                return float4(pow(max(c, 0.), 1. / 2.2) + n / 255., 1.);
                #endif
            }
            ENDCG
        }
    }
}
