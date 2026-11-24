Shader "Rotation/UI/PhaseBubble"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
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
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 local : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 _ClipRect;
            float4 _BoardOriginPitch; // xy = board origin (local px), z = cellPitch, w = globalAlpha
            int _BubbleCount;
            float4 _Bubbles[16];     // xy = grid pos, z = halfSize, w = roundness
            float4 _BubbleSats[16];  // xy = sat1 offset, zw = sat2 offset
            float4 _BubbleStyle[16]; // x = satRadius, y = popRingRadius, z = bubbleOpacity, w = hueKind

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xy;
                o.color = v.color;
                return o;
            }

            float SdfSmoothMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / max(k, 0.0001));
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            float3 ResolveHue(float kind)
            {
                if (kind < 0.5) return float3(0.20, 0.90, 1.00); // cyan laser / frost
                if (kind < 1.5) return float3(1.00, 0.76, 0.30); // warm crate / block
                if (kind < 2.5) return float3(0.56, 0.60, 1.00); // cross laser indigo-cyan
                return float3(1.00, 0.40, 0.32);                 // coral mine
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float pitch = max(_BoardOriginPitch.z, 4.0);
                float2 p = (i.local - _BoardOriginPitch.xy) / pitch;
                float aa = 1.35 / pitch;

                float dField = 50.0;
                float3 colorSum = float3(0.0, 0.0, 0.0);
                float weightSum = 0.0001;
                float maxOpacity = 0.0;
                float specAccum = 0.0;
                float ringAlpha = 0.0;
                float3 ringColor = float3(1.0, 1.0, 1.0);

                [unroll]
                for (int idx = 0; idx < 16; idx++)
                {
                    if (idx < _BubbleCount)
                    {
                        float4 b = _Bubbles[idx];
                        float4 sat = _BubbleSats[idx];
                        float4 st = _BubbleStyle[idx];
                        float3 hue = ResolveHue(st.w);
                        float2 rel = p - b.xy;

                        if (b.z > 0.005 && st.z > 0.005)
                        {
                            float2 boxHalf = max(float2(b.z - b.w, b.z - b.w), 0.0);
                            float2 q = abs(rel) - boxHalf;
                            float dCluster = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - b.w;

                            if (st.x > 0.005)
                            {
                                float dSat1 = length(rel - sat.xy) - st.x;
                                float dSat2 = length(rel - sat.zw) - st.x * 0.75;
                                dCluster = SdfSmoothMin(dCluster, dSat1, 0.24);
                                dCluster = SdfSmoothMin(dCluster, dSat2, 0.20);
                            }

                            dField = SdfSmoothMin(dField, dCluster, 0.30);
                            float w = exp(-max(dCluster, -0.25) * 3.8) * st.z;
                            colorSum += hue * w;
                            weightSum += w;
                            maxOpacity = max(maxOpacity, st.z);

                            float glintDist = length(rel - float2(-b.z * 0.36, b.z * 0.36));
                            float glint = smoothstep(b.z * 0.44, 0.0, glintDist) * smoothstep(aa, -aa, dCluster + 0.04) * st.z;
                            specAccum = max(specAccum, glint);
                        }

                        if (st.y > 0.01)
                        {
                            float ringProg = saturate((st.y - 0.44) / 0.72);
                            float ringWidth = lerp(0.042, 0.008, ringProg);
                            float dRing = abs(length(rel) - st.y) - ringWidth;
                            float rMask = smoothstep(aa, -aa, dRing) * (1.0 - ringProg) * 0.90;
                            if (rMask > ringAlpha)
                            {
                                ringAlpha = rMask;
                                ringColor = lerp(hue, float3(1.0, 1.0, 1.0), 0.58);
                            }
                        }
                    }
                }

                float bodyMask = smoothstep(aa, -aa, dField);
                float rimMask = smoothstep(aa, -aa, abs(dField + 0.026) - 0.032);
                float edgeFresnel = saturate(1.0 + dField * 2.7);
                float3 baseHue = colorSum / weightSum;

                float bubbleAlpha = bodyMask * saturate(0.14 + 0.54 * edgeFresnel * edgeFresnel + rimMask * 0.86 + specAccum * 0.80) * maxOpacity;
                float3 bubbleRgb = lerp(baseHue, float3(1.0, 1.0, 1.0), saturate(rimMask * 0.62 + specAccum * 0.92));

                float outAlpha = saturate(bubbleAlpha + ringAlpha * (1.0 - bubbleAlpha));
                float3 outRgb = outAlpha > 0.0001
                    ? (bubbleRgb * bubbleAlpha + ringColor * ringAlpha * (1.0 - bubbleAlpha)) / outAlpha
                    : bubbleRgb;

                outAlpha *= _BoardOriginPitch.w * i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                    outAlpha *= UnityGet2DClipping(i.local, _ClipRect);
                #endif
                return fixed4(outRgb, outAlpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
