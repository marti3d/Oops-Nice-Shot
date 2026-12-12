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
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };

            fixed4 _FillColor, _RimColor;
            float4 _Center;
            float _Radius, _RimWidth, _Aspect;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 d = (i.uv - _Center.xy) * float2(_Aspect, 1);
                float dist = length(d);
                float aa = fwidth(dist) * 1.2;

                float outside = smoothstep(_Radius + _RimWidth - aa, _Radius + _RimWidth + aa, dist);
                float lip = smoothstep(_Radius - aa, _Radius + aa, dist);
                float shade = 1 - 0.22 * (1 - saturate((dist - _Radius - _RimWidth) / (_RimWidth * 2.5)));
                fixed4 fill = fixed4(_FillColor.rgb * lerp(1, shade, outside), _FillColor.a);
                fixed4 col = lerp(_RimColor, fill, outside);
                col.a *= lip;
                col.a *= i.color.a;
                return col;
            }
            ENDCG
        }
    }
}
