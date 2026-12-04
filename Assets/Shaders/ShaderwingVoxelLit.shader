Shader "Shaderwing/VoxelWorldLit"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _Smoothness("Smoothness", Range(0, 1)) = 0.08
        _GrainStrength("Micro Surface Grain", Range(0, 0.45)) = 0.16
        _GrainScale("Grain Scale", Float) = 3.2
        _BumpStrength("Procedural Normal Bump", Range(0, 1.2)) = 0.42
        _EdgeDarken("Voxel Edge Bevel AO", Range(0, 0.45)) = 0.14
        _GridScale("Voxel Grid Scale", Float) = 2.0
        _RimStrength("Sunset Rim Strength", Range(0, 1)) = 0.08
        _MaterialStyle("Material Style (0=Stone,1=Foliage,2=Wood,3=Snow,4=Soft)", Float) = 0.0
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

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Smoothness;
            half _GrainStrength;
            float _GrainScale;
            half _BumpStrength;
            half _EdgeDarken;
            float _GridScale;
            half _RimStrength;
            float _MaterialStyle;
            float _IsWater;
            float _WaterWaveSpeed;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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

            // Smooth 3D Value Noise (khử hoàn toàn hiệu ứng chấm vuông phẳng lì kiểu nhựa!)
            float SmoothNoise3D(float3 p)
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

            float EvalSurfaceHeight(float3 posWS, float style, float scale, bool detailOctave)
            {
                float3 p = posWS * scale;
                if (style > 1.5 && style < 2.5)
                {
                    // Gỗ / Thân cây: thớ vân dọc kéo giãn
                    float3 wp = float3(p.x * 2.1, p.y * 0.42, p.z * 2.1);
                    float n1 = SmoothNoise3D(wp);
                    if (!detailOctave) return n1;
                    float n2 = SmoothNoise3D(wp * 2.6 + 11.7);
                    return n1 * 0.68 + n2 * 0.32;
                }
                else if (style > 0.5 && style < 1.5)
                {
                    // Cỏ / Lá hữu cơ: hạt lá dày đan xen
                    float n1 = SmoothNoise3D(p * 1.45);
                    if (!detailOctave) return n1;
                    float n2 = SmoothNoise3D(p * 3.2 + 5.4);
                    return n1 * 0.58 + n2 * 0.42;
                }
                else if (style > 2.5 && style < 3.5)
                {
                    // Tuyết / Tinh thể: gợn mềm + hạt mịn
                    float n1 = SmoothNoise3D(p * 0.75);
                    if (!detailOctave) return n1;
                    float n2 = SmoothNoise3D(p * 2.4 + 9.1);
                    return n1 * 0.72 + n2 * 0.28;
                }
                else
                {
                    // Đá / Đất / Địa tầng: vân lớp ngang + sỏi gồ ghề
                    float3 sp = float3(p.x * 0.85, p.y * 1.65, p.z * 0.85);
                    float n1 = SmoothNoise3D(sp);
                    float strata = sin(posWS.y * 2.6 + n1 * 3.8) * 0.5 + 0.5;
                    if (!detailOctave) return n1 * 0.78 + strata * 0.22;
                    float n2 = SmoothNoise3D(p * 2.4 + 19.3);
                    return n1 * 0.52 + n2 * 0.30 + strata * 0.18;
                }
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
                float3 geomNormal = normalize(IN.normalWS);
                float3 normalWS = geomNormal;
                float3 rawViewVec = GetWorldSpaceViewDir(posWS);
                float viewDistSq = dot(rawViewVec, rawViewVec);
                float3 viewDirWS = rawViewVec * rsqrt(max(0.0001, viewDistSq));

                half3 albedo = _BaseColor.rgb;
                half smoothness = _Smoothness;
                half cavityAO = 1.0;

                if (_IsWater > 0.5)
                {
                    float t = _Time.y * _WaterWaveSpeed;
                    float w1 = sin(posWS.x * 0.95 + t) * cos(posWS.z * 0.85 - t * 0.75);
                    float w2 = sin((posWS.x * 1.4 - posWS.z * 1.1) - t * 1.35) * 0.55;
                    float w3 = viewDistSq < 8100.0
                        ? (SmoothNoise3D(float3(posWS.x * 1.8 + t * 0.6, t * 0.4, posWS.z * 1.8 - t * 0.5)) - 0.5) * 0.7
                        : 0.0;
                    float3 rippleN = normalize(normalWS + float3((w1 + w2 + w3) * 0.16, 0.0, (w1 - w2 - w3) * 0.16));
                    normalWS = rippleN;

                    half fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.2);
                    half3 deepWater = albedo * 0.68;
                    half3 shallowTint = albedo * 1.12 + half3(0.02, 0.08, 0.06);
                    half3 skyReflect = half3(0.95, 0.74, 0.66);
                    albedo = lerp(deepWater, shallowTint, saturate(w1 * 0.5 + 0.5));
                    albedo = lerp(albedo, skyReflect, fresnel * 0.52);
                    smoothness = 0.88;
                }
                else if (_MaterialStyle < 3.5)
                {
                    // LOD theo khoảng cách: giữ 100% chi tiết bump nổi khối ở tầm gần (< 52m), cắt 67%-80% phép tính băm 3D ở xa!
                    bool useDetailOctave = viewDistSq < 13225.0; // 115m
                    float hCenter = EvalSurfaceHeight(posWS, _MaterialStyle, _GrainScale, useDetailOctave);
                    float macroVar = SmoothNoise3D(posWS * 0.065 + 31.7);

                    // Procedural World-Space Bump Mapping (chỉ tính gradient vi phân trong bán kính 54m quanh camera)
                    if (_BumpStrength > 0.005 && viewDistSq < 2916.0)
                    {
                        float bumpFade = 1.0 - smoothstep(1444.0, 2916.0, viewDistSq); // Mượt dần từ 38m -> 54m
                        float eps = 0.09;
                        float hx = EvalSurfaceHeight(posWS + float3(eps, 0, 0), _MaterialStyle, _GrainScale, true);
                        float hy = EvalSurfaceHeight(posWS + float3(0, eps, 0), _MaterialStyle, _GrainScale, true);
                        float hz = EvalSurfaceHeight(posWS + float3(0, 0, eps), _MaterialStyle, _GrainScale, true);
                        float3 grad = float3(hx - hCenter, hy - hCenter, hz - hCenter) / eps;
                        grad -= geomNormal * dot(grad, geomNormal);
                        normalWS = normalize(geomNormal - grad * (_BumpStrength * 0.34 * bumpFade));
                    }

                    // Biến thiên sắc độ tự nhiên theo mảng địa hình lớn + vân bề mặt chi tiết (hết màu phẳng đồ chơi!)
                    float detailSigned = (hCenter - 0.5) * 2.0;
                    float macroSigned = (macroVar - 0.5) * 2.0;
                    albedo *= (1.0 + detailSigned * _GrainStrength + macroSigned * (_GrainStrength * 0.55));

                    // Với Cỏ/Lá: mảng nắng hơi ấm vàng nhẹ, mảng râm xanh trầm sâu tự nhiên
                    if (_MaterialStyle > 0.5 && _MaterialStyle < 1.5)
                    {
                        half3 warmTint = half3(1.06, 1.02, 0.86);
                        half3 coolTint = half3(0.86, 0.98, 0.94);
                        albedo *= lerp(coolTint, warmTint, macroVar);
                    }
                    // Với Đá/Đất đỏ: các rãnh lõm tối màu hơn (micro-cavity) cho cảm giác đá thô thật
                    else if (_MaterialStyle < 0.5)
                    {
                        cavityAO = lerp(0.84, 1.06, hCenter);
                        albedo *= cavityAO;
                    }

                    // Bevel AO ở viền cạnh khối Voxel (tạo cảm giác khối chạm khắc tinh xảo thay vì khối nhựa dính bệt)
                    float3 cellCoord = frac(posWS / max(0.25, _GridScale));
                    float3 edgeDist = min(cellCoord, 1.0 - cellCoord);
                    float3 mask = 1.0 - abs(geomNormal);
                    float minEdge = min(
                        lerp(1.0, edgeDist.x, mask.x),
                        min(lerp(1.0, edgeDist.y, mask.y), lerp(1.0, edgeDist.z, mask.z))
                    );
                    float bevelAO = smoothstep(0.0, 0.13, minEdge);
                    albedo *= lerp(1.0 - _EdgeDarken, 1.0, bevelAO);

                    // Độ tương phản sáng trên đỉnh / tối dưới gầm giúp khối 3D rõ chiều sâu
                    float hemiTone = lerp(0.82, 1.05, saturate(geomNormal.y * 0.5 + 0.5));
                    albedo *= hemiTone;
                }

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half litFactor = NdotL * shadowAtten;

                // Khởi tạo ánh sáng trực tiếp + giả lập tán xạ xuyên lá mềm mại cho tán cây/hoa anh đào
                half3 diffuse = mainLight.color * litFactor;
                if (_MaterialStyle > 0.5 && _MaterialStyle < 1.5)
                {
                    half backLight = saturate(dot(viewDirWS, -mainLight.direction)) * 0.35 + 0.15;
                    half wrap = saturate((dot(normalWS, mainLight.direction) + 0.35) / 1.35);
                    diffuse += mainLight.color * (albedo * backLight * wrap * shadowAtten * 0.28);
                }

                // PBR Specular chuẩn (bề mặt lì roughness cao gần như = 0 -> DIỆT SẠCH ĐỐM BÓNG NHỰA!)
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                half NdotH = saturate(dot(normalWS, halfVec));
                half NdotV = saturate(dot(normalWS, viewDirWS));
                half fresnelSpec = 0.04 + 0.96 * pow(1.0 - NdotV, 5.0);
                float specPow = exp2(9.0 * smoothness + 2.0);
                half specStrength = smoothness * smoothness * (_IsWater > 0.5 ? 1.55 : 0.42);
                half spec = pow(NdotH, specPow) * specStrength * (0.35 + 0.65 * fresnelSpec) * litFactor;
                half3 specularColor = mainLight.color * spec;

                // Ánh sáng môi trường cân bằng Nóng - Lạnh có chiều sâu (không còn bị nâng sáng hồng phẳng lì!)
                half3 shAmbient = SampleSH(normalWS);
                half3 coolShadowFill = lerp(half3(0.14, 0.12, 0.20), half3(0.26, 0.20, 0.26), normalWS.y * 0.5 + 0.5);
                half3 ambient = lerp(coolShadowFill, shAmbient * 0.72, 0.55) * cavityAO;

                // Tích hợp trực tiếp Screen Space Ambient Occlusion (SSAO) nếu URP Renderer đang bật!
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
                    ambient *= aoFactor.indirectAmbientOcclusion;
                    diffuse *= aoFactor.directAmbientOcclusion;
                #endif

                // Viền ngược sáng rất tinh tế (chỉ nhấn nhẹ vùng nắng, không phủ sáng nhựa toàn khối)
                half rim = pow(1.0 - NdotV, 4.0) * saturate(normalWS.y * 0.5 + 0.45) * saturate(0.25 + 0.75 * litFactor);
                half3 rimLight = half3(1.0, 0.76, 0.54) * rim * _RimStrength;

                half3 additionalDiffuse = half3(0, 0, 0);
                #ifdef _ADDITIONAL_LIGHTS
                    if (viewDistSq < 19600.0)
                    {
                        uint pixelLightCount = GetAdditionalLightsCount();
                        for (uint li = 0u; li < pixelLightCount; ++li)
                        {
                            Light addLight = GetAdditionalLight(li, posWS);
                            half addNdotL = saturate(dot(normalWS, addLight.direction));
                            additionalDiffuse += addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                        }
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

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings DepthNormalsVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DepthNormalsFragment(Varyings input) : SV_TARGET
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
