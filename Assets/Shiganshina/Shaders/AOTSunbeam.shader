Shader "AOT/Soft Sunbeam"
{
    Properties
    {
        _Color ("Beam Color", Color) = (1.0, 0.92, 0.74, 0.075)
        _FadePower ("Edge Softness", Range(0.5, 5.0)) = 2.0
        _VerticalFade ("Vertical Fade", Range(0.2, 3.0)) = 1.15
        _NearFadeStart ("Near Camera Fade Start", Float) = 6.0
        _NearFadeEnd ("Near Camera Fade End", Float) = 20.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SunbeamForward"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _FadePower;
                half _VerticalFade;
                float _NearFadeStart;
                float _NearFadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                half ndv = abs(dot(normalize(input.normalWS), viewDir));
                half edgeFade = pow(saturate(ndv), _FadePower);

                // Smooth fade at top & bottom ends of each light shaft
                half vFade = pow(saturate(sin(input.uv.y * 3.14159265h)), _VerticalFade);

                // Smooth fade when camera enters the shaft so it never blinds the player
                float camDist = distance(_WorldSpaceCameraPos, input.positionWS);
                half nearFade = saturate((camDist - _NearFadeStart) / max(0.1, _NearFadeEnd - _NearFadeStart));

                half alpha = _Color.a * edgeFade * vFade * nearFade;
                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
