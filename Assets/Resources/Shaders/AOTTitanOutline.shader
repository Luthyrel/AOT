Shader "Hidden/AOT/TitanOutline"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (1, 1, 1, 0.95)
        _OutlineWidth ("Outline Width (px)", Float) = 2.5
    }
    SubShader
    {
        Tags { "Queue"="Transparent+50" "RenderType"="Transparent" "IgnoreProjector"="True" }

        // Pass 1: Write Titan interior silhouette into stencil bit 2 without drawing color
        Pass
        {
            Name "TitanSenseMask"
            Cull Back
            ZWrite Off
            ZTest Always
            ColorMask 0

            Stencil
            {
                Ref 2
                ReadMask 2
                WriteMask 2
                Comp Always
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return 0;
            }
            ENDCG
        }

        // Pass 2: Draw thin screen-space white outline ONLY outside the masked interior, always visible
        Pass
        {
            Name "TitanSenseOutline"
            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 2
                ReadMask 2
                WriteMask 2
                Comp NotEqual
                Pass Keep
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _OutlineColor;
            float _OutlineWidth;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float4 clipPos = UnityObjectToClipPos(v.vertex);
                float3 worldNormal = mul((float3x3)unity_ObjectToWorld, v.normal);
                float3 clipNormal = mul((float3x3)UNITY_MATRIX_VP, worldNormal);
                float2 dir = clipNormal.xy;
                float len = length(dir);
                if (len > 0.0001)
                {
                    dir /= len;
                    float2 pxOffset = dir * (_OutlineWidth / max(_ScreenParams.xy, float2(1.0, 1.0))) * 2.0;
                    clipPos.xy += pxOffset * clipPos.w;
                }
                o.pos = clipPos;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }

        // Pass 3: Clear stencil bit 2 so overlapping Titans do not clip each other's outlines
        Pass
        {
            Name "TitanSenseClearMask"
            Cull Back
            ZWrite Off
            ZTest Always
            ColorMask 0

            Stencil
            {
                Ref 0
                ReadMask 2
                WriteMask 2
                Comp Always
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return 0;
            }
            ENDCG
        }
    }
    Fallback Off
}
