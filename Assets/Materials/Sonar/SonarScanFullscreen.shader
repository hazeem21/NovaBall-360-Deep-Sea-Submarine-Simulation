// Sonar ping you can SEE travelling through the world: a green shell expanding from the submarine.
// URP version (was an HDRP Custom Pass shader). SonarScanEffect.cs draws it over the whole screen,
// after the scene and before post-processing, so it works in VR too.
// Wherever the expanding shell touches terrain or creatures it lights them up green, and leaves a short
// fading "echo" behind. Driven by global shader values set by SonarScanEffect.cs.
Shader "FullScreen/SonarScan"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Sonar Scan"
            ZWrite Off      // a screen overlay: never writes depth
            ZTest Always    // and is never hidden by anything
            Blend One One   // ADD our green on top of the image that is already there
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert              // full-screen triangle vertex shader, from Blit.hlsl
            #pragma fragment Frag
            #pragma multi_compile _ _USE_DRAW_PROCEDURAL   // needed by Blit.hlsl on some platforms

            // URP basics (matrices, helpers) + the full-screen "Vert" + the camera depth texture
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _SonarPingOrigin;     // xyz = world position of the ping, w = 1 while a ping is alive
            float4 _SonarPingParams;     // x = current radius (m), y = max range (m), z = front width (m), w = echo trail (m)
            float4 _SonarPingColor;      // rgb = colour, a = brightness (same at every depth)

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);   // VR: pick the right eye
                if (_SonarPingOrigin.w < 0.5) return 0;            // no ping: add nothing

                // 1) how far away is the thing under this pixel?
                float2 uv = input.texcoord;
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    if (depth <= 0.0) return 0;   // nothing there (open water / sky): no echo
                #else
                    if (depth >= 1.0) return 0;
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);   // OpenGL-style depth needs remapping
                #endif

                // 2) turn screen position + depth back into a world position
                float3 posWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);

                // 3) the same wave maths as the HDRP version
                float d = distance(posWS, _SonarPingOrigin.xyz);
                float radius = _SonarPingParams.x;
                float range = _SonarPingParams.y;
                if (d > range) return 0;

                float width = _SonarPingParams.z;
                float behind = radius - d;                                   // >0: the front already passed this point
                float front = exp(-(behind * behind) / (width * width));     // bright leading edge
                float echo = behind > 0 ? exp(-behind / _SonarPingParams.w) * 0.35 : 0;
                // faint contour lines every 5 m inside the echo, to read the shape of the seabed
                float contour = behind > 0 ? (1.0 - saturate(abs(frac(d / 5.0) - 0.5) * 2.0 / 0.08)) * echo * 0.8 : 0;
                float nearFade = smoothstep(4.0, 10.0, d);                   // don't light up our own hull
                float energy = 1.0 - saturate(radius / range);               // the ping weakens as it spreads
                energy *= energy;

                float a = saturate((front + echo + contour) * (0.25 + 0.75 * energy)) * nearFade;
                float3 col = _SonarPingColor.rgb * _SonarPingColor.a * a;
                return float4(col, 0);
            }
            ENDHLSL
        }
    }
}
