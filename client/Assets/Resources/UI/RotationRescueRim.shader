Shader "Rotation/UI/RescueRim"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct Data { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Pixel { float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float2 local:TEXCOORD1; };
            sampler2D _MainTex;
            float4 _MainTex_TexelSize, _ClipRect;
            Pixel vert(Data v)
            {
                Pixel o; o.local=v.vertex.xy; o.vertex=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv; o.color=v.color; return o;
            }
            fixed4 frag(Pixel i):SV_Target
            {
                fixed4 c=tex2D(_MainTex,i.uv);
                float2 d=2.0*_MainTex_TexelSize.xy;
                fixed rim=max(max(tex2D(_MainTex,i.uv+d).a,tex2D(_MainTex,i.uv-d).a),
                              max(tex2D(_MainTex,i.uv+float2(d.x,-d.y)).a,tex2D(_MainTex,i.uv+float2(-d.x,d.y)).a));
                fixed alpha=max(c.a,rim);
                c.rgb=lerp(fixed3(1,1,1),c.rgb*i.color.rgb,c.a/max(alpha,.001));
                c.a=alpha*i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                    c.a*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                return c;
            }
            ENDCG
        }
    }
}
