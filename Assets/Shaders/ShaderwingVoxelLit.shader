Shader "Shaderwing/VoxelWorldLit"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _Smoothness("Smoothness", Range(0, 1)) = 0.18
        _GrainStrength("Micro Surface Grain", Range(0, 0.35)) = 0.10
        _GrainScale("Grain Scale", Float) = 3.5
        _EdgeDarken("Voxel Edge Bevel AO", Range(0, 0.35)) = 0.11
        _GridScale("Voxel Grid Scale", Float) = 1.0
        _RimStrength("Sunset Rim Strength", Range(0, 1)) = 0.22
        _IsWater("Is Water", Float) = 0.0
        _WaterWaveSpeed("Water Wave Speed", Float) = 1.8
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
                half _Smoothness;
                half _GrainStrength;
                float _GrainScale;
                half _EdgeDarken;
                float _GridScale;
                half _RimStrength;
                float _IsWater;
                float _WaterWaveSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float fogFactor   : TEXCOORD2;
            };

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 posWS = IN.positionWS;
                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(posWS));

                half3 albedo = _BaseColor.rgb;
                half smoothness = _Smoothness;

                if (_IsWater > 0.5)
                {
                    float t = _Time.y * _WaterWaveSpeed;
                    float w1 = sin(posWS.x * 1.15 + t) * cos(posWS.z * 0.95 - t * 0.8);
                    float w2 = sin((posWS.x + posWS.z) * 1.8 - t * 1.35) * 0.5;
                    float3 rippleN = normalize(normalWS + float3((w1 + w2) * 0.14, 0.0, (w1 - w2) * 0.14));
                    normalWS = rippleN;

                    half fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.0);
                    half3 skyReflect = half3(1.0, 0.78, 0.68);
                    albedo = lerp(albedo * (0.92 + w1 * 0.08), skyReflect, fresnel * 0.45);
                    smoothness = 0.92;
                }
                else
                {
                    float nFine = ValueNoise3D(posWS * _GrainScale);
                    float nMacro = ValueNoise3D(posWS * (_GrainScale * 0.28) + 17.3);
                    float grain = ((nFine * 0.65 + nMacro * 0.35) - 0.5) * 2.0;
                    albedo *= (1.0 + grain * _GrainStrength);

                    float3 cellCoord = frac(posWS / max(0.25, _GridScale));
                    float3 edgeDist = min(cellCoord, 1.0 - cellCoord);
                    float3 mask = 1.0 - abs(normalWS);
                    float minEdge = min(
                        lerp(1.0, edgeDist.x, mask.x),
                        min(lerp(1.0, edgeDist.y, mask.y), lerp(1.0, edgeDist.z, mask.z))
                    );
                    float bevelAO = smoothstep(0.0, 0.10, minEdge);
                    albedo *= lerp(1.0 - _EdgeDarken, 1.0, bevelAO);

                    float topBoost = saturate(normalWS.y) * 0.08;
                    albedo *= (1.0 + topBoost);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

                half3 diffuse = mainLight.color * (NdotL * shadowAtten);

                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                float specPow = exp2(10.0 * smoothness + 1.0);
                half spec = pow(saturate(dot(normalWS, halfVec)), specPow) * smoothness * shadowAtten * NdotL;
                half3 specularColor = mainLight.color * spec * (_IsWater > 0.5 ? 1.4 : 0.45);

                half3 ambient = SampleSH(normalWS) * 0.85;
                half3 sunsetBounce = lerp(half3(0.22, 0.15, 0.24), half3(0.32, 0.22, 0.26), normalWS.y * 0.5 + 0.5);
                ambient = max(ambient, sunsetBounce);

                half rim = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.2) * saturate(normalWS.y * 0.5 + 0.6);
                half3 rimLight = half3(1.0, 0.68, 0.46) * rim * _RimStrength * (0.4 + 0.6 * shadowAtten);

                half3 additionalDiffuse = half3(0, 0, 0);
                #ifdef _ADDITIONAL_LIGHTS
                    uint pixelLightCount = GetAdditionalLightsCount();
                    for (uint li = 0u; li < pixelLightCount; ++li)
                    {
                        Light addLight = GetAdditionalLight(li, posWS);
                        half addNdotL = saturate(dot(normalWS, addLight.direction));
                        additionalDiffuse += addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                    }
                #endif

                half3 finalColor = albedo * (ambient + diffuse + additionalDiffuse) + specularColor + rimLight + _EmissionColor.rgb;
                finalColor = MixFog(finalColor, IN.fogFactor);

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
