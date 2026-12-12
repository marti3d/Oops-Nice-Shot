Shader "MiniGolf/EdgeOutline"
{
    Properties
    {
        _OutlineColor ("Outline Color (A = strength)", Color) = (0.08, 0.12, 0.18, 0.75)
        _ColorMultiply ("Keep Scene Color", Range(0, 1)) = 0.35
        _Thickness ("Thickness (px at 1080p)", Range(0.5, 4)) = 1.25
        _DepthThreshold ("Silhouette Threshold (px)", Range(0, 20)) = 4
        _DepthSoftness ("Silhouette Softness (px)", Range(0.01, 20)) = 6
        _GrazingCutoff ("Grazing Cutoff (N.V)", Range(0.01, 0.5)) = 0.2
        _NormalThreshold ("Normal Threshold", Range(0, 2)) = 0.9
        _NormalStrength ("Normal Edge Strength", Range(0, 1)) = 0
        _FadeStart ("Fade Start (eye depth)", Float) = 600
        _FadeEnd ("Fade End (eye depth)", Float) = 800
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "EdgeOutline"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float4 _OutlineColor;
            float _ColorMultiply;
            float _Thickness;
            float _DepthThreshold;
            float _DepthSoftness;
            float _GrazingCutoff;
            float _NormalThreshold;
            float _NormalStrength;
            float _FadeStart;
            float _FadeEnd;

            bool SurfacePosition(float2 uv, out float3 positionWS)
            {
                float rawDepth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool hasGeometry = rawDepth > 0.000001;
                float deviceDepth = rawDepth;
            #else
                bool hasGeometry = rawDepth < 0.999999;
                float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
            #endif
                positionWS = ComputeWorldSpacePosition(uv, deviceDepth, UNITY_MATRIX_I_VP);
                return hasGeometry;
            }

            float ViewDepth(float3 positionWS)
            {
                return dot(positionWS - _WorldSpaceCameraPos, GetViewForwardDir());
            }

            float PixelWorldSize(float viewDepth)
            {
                float projScale = 2.0 / (unity_CameraProjection._m11 * _ScaledScreenParams.y);
                return unity_OrthoParams.w > 0.5 ? projScale : projScale * max(viewDepth, 0.001);
            }

            float PlaneReliability(float3 positionWS, float3 normalWS)
            {
                float3 toCamera = unity_OrthoParams.w > 0.5
                    ? -GetViewForwardDir()
                    : normalize(_WorldSpaceCameraPos - positionWS);
                float facing = abs(dot(normalWS, toCamera));
                return smoothstep(_GrazingCutoff * 0.5, _GrazingCutoff, facing);
            }

            float PlaneSeparationPx(float3 centerPos, float3 centerNormal, float centerReliability,
                                    float2 uv, float pixelSize)
            {
                float3 neighbourPos;
                if (!SurfacePosition(uv, neighbourPos))
                    return 1e5;
                float3 neighbourNormal = SampleSceneNormals(uv);
                float3 delta = neighbourPos - centerPos;
                float depthGap = abs(ViewDepth(neighbourPos) - ViewDepth(centerPos));
                float sameSurface = smoothstep(0.85, 0.95, dot(centerNormal, neighbourNormal));
                float centerTrust = max(centerReliability, sameSurface);
                float neighbourTrust = max(PlaneReliability(neighbourPos, neighbourNormal), sameSurface);
                float toCenterPlane = lerp(depthGap, abs(dot(delta, centerNormal)), centerTrust);
                float toNeighbourPlane = lerp(depthGap, abs(dot(delta, neighbourNormal)), neighbourTrust);
                return min(toCenterPlane, toNeighbourPlane) / pixelSize;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord.xy, 0);

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float offsetPx = max(0.5, _Thickness * _ScaledScreenParams.y / 1080.0);
                float2 texel = offsetPx / _ScaledScreenParams.xy;

                float3 centerPos;
                bool centerHasGeometry = SurfacePosition(uv, centerPos);
                float3 centerNormal = SampleSceneNormals(uv);
                float centerDepth = ViewDepth(centerPos);
                float centerReliability = PlaneReliability(centerPos, centerNormal);
                float pixelSize = max(PixelWorldSize(centerDepth), 1e-5);

                float coverage = 0.0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        if (x == 0 && y == 0)
                            continue;
                        float weight = (x == 0 || y == 0) ? 1.0 : 0.7071;
                        float separationPx = centerHasGeometry
                            ? PlaneSeparationPx(centerPos, centerNormal, centerReliability,
                                                uv + texel * float2(x, y), pixelSize)
                            : 0.0;
                        coverage += weight * smoothstep(_DepthThreshold, _DepthThreshold + _DepthSoftness, separationPx);
                    }
                }
                float depthEdge = saturate(coverage / 2.4);

                float3 n0 = SampleSceneNormals(uv + texel * float2(-1, -1));
                float3 n1 = SampleSceneNormals(uv + texel * float2( 1,  1));
                float3 n2 = SampleSceneNormals(uv + texel * float2( 1, -1));
                float3 n3 = SampleSceneNormals(uv + texel * float2(-1,  1));
                float normalDiff = length(n0 - n1) + length(n2 - n3);
                float normalEdge = smoothstep(_NormalThreshold, _NormalThreshold + 0.25, normalDiff) * _NormalStrength;

                float edge = saturate(max(depthEdge, normalEdge));
                edge *= 1.0 - smoothstep(_FadeStart, _FadeEnd, centerDepth);

                half3 lineColor = lerp(_OutlineColor.rgb, scene.rgb * _OutlineColor.rgb * 2.0, _ColorMultiply);
                scene.rgb = lerp(scene.rgb, lineColor, edge * _OutlineColor.a);
                return scene;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
