Shader "MiniGolf/UI/HoleTransition"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _FillColor ("Fill Color", Color) = (0.16, 0.18, 0.18, 1)
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _Center ("Center", Vector) = (0.5, 0.5, 0, 0)
        _Radius ("Radius", Float) = 2
        _RimWidth ("Rim Width", Float) = 0.014
        _Aspect ("Aspect", Float) = 1.7778

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" "RenderPipeline" = "UniversalPipeline" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float4 localPos : TEXCOORD1; };

            CBUFFER_START(UnityPerMaterial)
                half4 _FillColor;
                half4 _RimColor;
                float4 _Center;
                float _Radius;
                float _RimWidth;
                float _Aspect;
            CBUFFER_END

            float4 _ClipRect;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                o.uv = v.uv;
                o.color = v.color;
                o.localPos = v.vertex;
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                float2 d = (i.uv - _Center.xy) * float2(_Aspect, 1);
                float dist = length(d);
                float aa = fwidth(dist) * 1.2;

                float outside = smoothstep(_Radius + _RimWidth - aa, _Radius + _RimWidth + aa, dist);
                float lip = smoothstep(_Radius - aa, _Radius + aa, dist);
                float shade = 1 - 0.22 * (1 - saturate((dist - _Radius - _RimWidth) / (_RimWidth * 2.5)));
                half4 fill = half4(_FillColor.rgb * lerp(1, shade, outside), _FillColor.a);
                half4 col = lerp(_RimColor, fill, outside);
                col.a *= lip;
                col.a *= i.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                float2 inside = step(_ClipRect.xy, i.localPos.xy) * step(i.localPos.xy, _ClipRect.zw);
                col.a *= inside.x * inside.y;
                #endif

                return col;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
