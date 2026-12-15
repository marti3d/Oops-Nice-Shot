Shader "MiniGolf/Ghost"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,0.35)
        _Cutoff("Source Cutoff", Range(0,1)) = 0
        _SourceAlpha("Source Alpha", Range(0,1)) = 1
        [HideInInspector] _GhostOpacity("Ghost Opacity Override", Float) = -1
    }
    SubShader
    {
        // Drawn after other transparents (water is "Transparent"): the huge water plane's bounds centre
        // is often closer to the camera than the ghost, so in the same queue it sorted after the ghost
        // and painted over it (the ghost writes no depth), making it vanish wherever water was behind it.
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+50" }
        Pass
        {
            Name "GhostForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _Cutoff, _SourceAlpha;
                float _GhostOpacity;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                float sourceAlpha = texel.a * _SourceAlpha;
                clip(sourceAlpha - _Cutoff);
                float opacity = saturate(_GhostOpacity < 0 ? _BaseColor.a : _GhostOpacity);
                return half4(texel.rgb * _BaseColor.rgb, sourceAlpha * opacity);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
