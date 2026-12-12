Shader "MiniGolf/WaterlineTint"
{
    Properties
    {
        _TintColor ("Tint Color", Color) = (0.25, 0.35, 0.55, 1)
        _Strength ("Strength", Range(0, 1)) = 0.6
        _WaterHeight ("Water Height (world Y)", Float) = 2.9
        _FadeHeight ("Fade Height (units above water)", Range(0.1, 20)) = 4
        _Falloff ("Falloff Curve", Range(0.25, 4)) = 1.5
        _WallMin ("Wall Detection (max |normal.y|)", Range(0.05, 0.95)) = 0.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "WaterlineTint"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float4 _TintColor;
            float _Strength;
            float _WaterHeight;
            float _FadeHeight;
            float _Falloff;
            float _WallMin;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord.xy, 0);

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                if (rawDepth <= 0.000001)
                    return scene;
                float deviceDepth = rawDepth;
            #else
                if (rawDepth >= 0.999999)
                    return scene;
                float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
            #endif
                float3 positionWS = ComputeWorldSpacePosition(uv, deviceDepth, UNITY_MATRIX_I_VP);
                float3 normalWS = SampleSceneNormals(uv);

                float wall = 1.0 - smoothstep(_WallMin - 0.1, _WallMin + 0.1, abs(normalWS.y));
                float height = saturate((positionWS.y - _WaterHeight) / max(_FadeHeight, 0.001));
                float amount = pow(1.0 - height, _Falloff) * wall * _Strength;

                scene.rgb = lerp(scene.rgb, scene.rgb * _TintColor.rgb, amount);
                return scene;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
