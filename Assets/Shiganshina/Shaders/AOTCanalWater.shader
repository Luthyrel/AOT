Shader "AOT/Canal Water"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.28, 0.52, 0.51, 0.72)
        _DeepColor    ("Deep Color", Color)    = (0.11, 0.25, 0.30, 0.94)
        _FoamColor    ("Foam Color", Color)    = (0.88, 0.93, 0.92, 0.65)
        _DepthRange   ("Depth Absorption (m)", Range(0.2, 8.0)) = 2.6
        _FoamWidth    ("Edge Foam Width (m)", Range(0.05, 2.0)) = 0.42
        _WaveScale    ("Wave Scale", Range(0.05, 1.5)) = 0.32
        _WaveSpeed    ("Wave Speed", Range(0.05, 2.0)) = 0.45
        _WaveStrength ("Wave Normal Strength", Range(0.0, 1.0)) = 0.28
        _Refraction   ("Refraction Strength", Range(0.0, 0.08)) = 0.014
        _Smoothness   ("Surface Smoothness", Range(0.1, 1.0)) = 0.88
        _SpecIntensity("Sun Specular Intensity", Range(0.0, 2.0)) = 0.75
        _SkyTint      ("Sky Reflection Tint", Color) = (0.64, 0.78, 0.88, 1.0)
        _FlowDir      ("Flow Direction (XZ)", Vector) = (0.0, 1.0, 0.0, 0.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half  _DepthRange;
                half  _FoamWidth;
                half  _WaveScale;
                half  _WaveSpeed;
                half  _WaveStrength;
                half  _Refraction;
                half  _Smoothness;
                half  _SpecIntensity;
                half4 _SkyTint;
                float4 _FlowDir;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Lightweight procedural wave height for dual-layer scrolling normals (no extra texture fetch).
            float WaveHeight(float2 p)
            {
                float w1 = sin(p.x * 1.3 + p.y * 0.9);
                float w2 = sin(p.x * -0.7 + p.y * 1.8 + 1.4);
                float w3 = sin(p.x * 2.4 - p.y * 2.1 + 3.1) * 0.5;
                float w4 = sin(p.x * 0.4 + p.y * 3.2 - 0.8) * 0.35;
                return (w1 + w2 + w3 + w4) * 0.35;
            }

            float3 ComputeWaveNormalWS(float2 xz, float time)
            {
                float2 flow = normalize(_FlowDir.xy + float2(0.0001, 0.0001));
                float2 p1 = xz * _WaveScale + flow * (time * _WaveSpeed);
                float2 p2 = xz * (_WaveScale * 1.65) + float2(-flow.y, flow.x) * (time * _WaveSpeed * 0.62) - flow * (time * _WaveSpeed * 0.38);

                const float eps = 0.08;
                float hC = WaveHeight(p1) + WaveHeight(p2) * 0.65;
                float hX = WaveHeight(p1 + float2(eps, 0)) + WaveHeight(p2 + float2(eps, 0)) * 0.65;
                float hZ = WaveHeight(p1 + float2(0, eps)) + WaveHeight(p2 + float2(0, eps)) * 0.65;

                float dx = (hX - hC) / eps * _WaveStrength;
                float dz = (hZ - hC) / eps * _WaveStrength;
                return normalize(float3(-dx, 1.0, -dz));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.screenPos  = ComputeScreenPos(posInputs.positionCS);
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 0.0001);
                float3 viewDirWS = normalize(_WorldSpaceCameraPos - IN.positionWS);
                float3 normalWS = ComputeWaveNormalWS(IN.positionWS.xz, _Time.y);

                // Depth difference between canal bed/walls behind the water and the water surface itself.
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float waterEyeDepth = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                float waterDepth = max(0.0, sceneEyeDepth - waterEyeDepth);

                // Gentle screen-space refraction offset scaled down near edges to avoid halos.
                float edgeMask = saturate(waterDepth / 0.8);
                float2 refractUV = clamp(screenUV + normalWS.xz * _Refraction * edgeMask, 0.002, 0.998);
                float rawRefractDepth = SampleSceneDepth(refractUV);
                float refractEyeDepth = LinearEyeDepth(rawRefractDepth, _ZBufferParams);
                if (refractEyeDepth < waterEyeDepth)
                {
                    refractUV = screenUV;
                }
                half3 underWaterCol = SampleSceneColor(refractUV);

                // Shallow-to-deep teal-slate absorption (anime-friendly, grounded).
                float depthFactor = saturate(waterDepth / max(_DepthRange, 0.1));
                half4 waterTint = lerp(_ShallowColor, _DeepColor, smoothstep(0.0, 1.0, depthFactor));
                half3 baseCol = lerp(underWaterCol, waterTint.rgb, waterTint.a);

                // Subtle bank & savak pier foam line.
                float foamNoise = 0.55 + 0.45 * sin(IN.positionWS.x * 1.9 + IN.positionWS.z * 2.3 + _Time.y * 1.2);
                float foamBand = (1.0 - smoothstep(0.0, max(_FoamWidth, 0.05), waterDepth)) * foamNoise;
                baseCol = lerp(baseCol, _FoamColor.rgb, saturate(foamBand * _FoamColor.a));

                // Fresnel sky reflection + main sun specular highlight.
                float ndotv = saturate(dot(normalWS, viewDirWS));
                float fresnel = pow(1.0 - ndotv, 4.0) * 0.55 + 0.06;
                baseCol = lerp(baseCol, _SkyTint.rgb, fresnel * 0.58);

                Light mainLight = GetMainLight();
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                float specPow = exp2(6.0 * _Smoothness + 3.0);
                float spec = pow(saturate(dot(normalWS, halfVec)), specPow);
                // Crisp subtle anime shimmer on sun-facing wave crests.
                spec = smoothstep(0.08, 0.72, spec) * _SpecIntensity;
                baseCol += mainLight.color * spec;

                baseCol = MixFog(baseCol, IN.fogFactor);
                half outAlpha = saturate(lerp(0.68, 0.96, edgeMask));
                return half4(baseCol, outAlpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
