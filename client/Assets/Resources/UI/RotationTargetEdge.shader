Shader "Rotation/UI/TargetEdge"
{
    Properties
    {
        [PerRendererData] _MainTex ("Region distance field", 2D) = "white" {}
        _MatchTex ("Correct coverage", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _RevealStart ("Reveal start", Float) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float4 local:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _MainTex, _MatchTex;
            fixed4 _Color;
            float4 _ClipRect;
            float _RevealStart;
            v2f vert(appdata v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local=v.vertex; o.vertex=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color*_Color; return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // Signed distance in grid-cell units; same-colour shared edges were removed before baking.
                float d=(tex2D(_MainTex,i.uv).r-.5)*2;
                clip(.6-abs(d));
                float visible=smoothstep(0,.35,_Time.y-_RevealStart);
                float m=tex2D(_MatchTex,i.uv).r;
                float2 stepUV=float2(.025,0);
                m=max(m,max(tex2D(_MatchTex,i.uv+stepUV).r,tex2D(_MatchTex,i.uv-stepUV).r));
                m=max(m,max(tex2D(_MatchTex,i.uv+stepUV.yx).r,tex2D(_MatchTex,i.uv-stepUV.yx).r));
                // Clean toy-like fluorescence: no noise, dissolve fragments or continuously moving bright ridge.
                // A narrow, soft crest without a flat opaque plateau; the outer glow stays light.
                float core=saturate(1-abs(d-.025)/.16); core*=core;
                float halo=saturate(1-abs(d)/.55); halo*=halo;
                float strength=.82+.18*m;
                float a=saturate((core*.68+halo*.43)*strength)*visible;
                a*=1-smoothstep(.48,.6,abs(d));
                float3 pigment=i.color.rgb*(.95+.05*halo);
                float3 rgb=lerp(pigment,lerp(i.color.rgb,float3(1,1,1),.76),core*(.36+.40*m));
                // Boost the whole coloured glow, not just the small white crest. No HDR/bloom dependency.
                rgb=saturate(rgb*1.35);
                fixed4 result=fixed4(rgb,a*i.color.a);
                #ifdef UNITY_UI_CLIP_RECT
                    result.a*=UnityGet2DClipping(i.local.xy,_ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(result.a-.001);
                #endif
                return result;
            }
            ENDCG
        }
    }
    Fallback Off
}
