Shader "Rotation/UI/RotatingGalaxy"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _GalaxyTex ("Baked Nebula RGB / Stars A", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _RotationSpeed ("Rotation Speed", Range(0,3)) = 1
        _FlowSpeed ("Cloud Speed", Range(0,3)) = 1
        _Brightness ("Brightness", Range(0.5,1.5)) = 1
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
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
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
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 cloudUV : TEXCOORD0;
                float2 starUV : TEXCOORD1;
                float4 localPosition : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _GalaxyTex;
            fixed4 _Color;
            float4 _ClipRect;
            float _RotationSpeed, _FlowSpeed;
            half _Brightness;

            v2f vert(appdata input)
            {
                v2f output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.localPosition = input.vertex;
                output.vertex = UnityObjectToClipPos(input.vertex);
                float4 screen = ComputeScreenPos(output.vertex);
                // Use the full screen, independent of the original sprite's atlas or crop.
                float2 p = (screen.xy / screen.w - .5) * _ScreenParams.xy
                    / min(_ScreenParams.x, _ScreenParams.y);
                float c, s;
                sincos(_Time.y * .035 * _RotationSpeed, s, c);
                float2 orbit = float2(c * p.x - s * p.y, s * p.x + c * p.y);
                // The baked source spans [-1.5,1.5]. Fit unusually wide screens within it.
                float fit = min(1.0, 2.8 * min(_ScreenParams.x, _ScreenParams.y)
                    / length(_ScreenParams.xy));
                orbit *= fit / 3.0;
                output.starUV = orbit + .5;
                // Small cloud motion is evaluated only at the quad's vertices. All expensive
                // HTML noise, logarithms and spiral shaping are already baked in the texture.
                float flow = _Time.y * .42 * .32 * _FlowSpeed;
                float2 drift = float2(sin(flow * .7), cos(flow * .6)) * .0015;
                output.cloudUV = orbit * (1.0 + sin(flow) * .006) + .5 + drift;
                output.color = input.color * _Color;
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                // Two filtered reads, one pass, no per-pixel noise or trigonometry.
                half3 nebula = tex2D(_GalaxyTex, input.cloudUV).rgb;
                half stars = tex2D(_GalaxyTex, input.starUV).a;
                fixed4 color = fixed4(saturate((nebula + stars * half3(.65,.8,1.0)) * _Brightness), 1.0) * input.color;
                #ifdef UNITY_UI_CLIP_RECT
                    color.a *= UnityGet2DClipping(input.localPosition.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - .001);
                #endif
                return color;
            }
            ENDCG
        }
    }
    Fallback Off
}
