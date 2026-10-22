Shader "SpatialRift/CrackReveal"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)

        _Reveal ("Reveal", Range(-0.1, 1.1)) = 1.1
        _Softness ("Dissolve Softness", Range(0.001, 0.2)) = 0.06

        _NoiseScale ("Noise Scale", Range(1, 30)) = 10
        _NoiseAmount ("Noise Amount", Range(0, 1)) = 0.35

        [HDR] _EdgeColor ("Energy Edge Color", Color) =
            (0.05, 0.8, 1, 1)

        _EdgeIntensity ("Energy Edge Intensity", Range(0, 10)) = 4
        _UseSpatialReveal ("World-space growth", Float) = 0
        _OriginWorld ("Socket origin", Vector) = (0,0,0,0)
        _RevealSpan ("Growth distance", Float) = 2.1
        [HideInInspector] _FinalePull ("Finale contraction", Float) = 0
        [HideInInspector] _FinaleClock ("Finale clock", Float) = 0
        [HideInInspector] _FinalePhase ("Finale channel", Float) = 0
        [HideInInspector] _FinaleCenter ("Finale world centre", Vector) = (0,0,0,0)
        [HideInInspector] _FinaleRight ("Finale portal right", Vector) = (1,0,0,0)
        [HideInInspector] _FinaleUp ("Finale portal up", Vector) = (0,1,0,0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "CrackDissolve"

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;

                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 positionWS : TEXCOORD1;

                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _EdgeColor;

                float _Reveal;
                float _Softness;
                float _NoiseScale;
                float _NoiseAmount;
                float _EdgeIntensity;
                float _UseSpatialReveal;
                float4 _OriginWorld;
                float _RevealSpan;
                float _FinalePull, _FinaleClock, _FinalePhase;
                float4 _FinaleCenter, _FinaleRight, _FinaleUp;
            CBUFFER_END

            // Finale-only presentation. At zero the original delivery shader is unchanged.
            // Do not compress Y: these are still the authored full-height branched cracks.
            float3 FinalePosition(float3 originalWS)
            {
                float pull = saturate(_FinalePull);
                float3 offset = originalWS - _FinaleCenter.xyz;
                float x = dot(offset, _FinaleRight.xyz);
                float y = dot(offset, _FinaleUp.xyz);
                float channel = _FinalePhase * 2.094395;
                float sway = sin(y * 3.1 + _FinaleClock * 1.35 + channel) * 0.018;
                return originalWS + _FinaleRight.xyz * pull * (-0.60 * x + sway);
            }

            float2 FinaleUV(float2 uv)
            {
                float pull = saturate(_FinalePull);
                // Taper the braid at all four borders so no texture edge is stretched.
                float ends = sin(saturate(uv.y) * 3.141593);
                float sides = smoothstep(0.0, 0.12, uv.x) * (1.0 - smoothstep(0.88, 1.0, uv.x));
                uv.x += pull * 0.012 * ends * ends * sides
                    * sin(uv.y * 13.5 - _FinaleClock * 1.7 + _FinalePhase * 2.094395);
                return uv;
            }

            float FinaleEnergy(float3 originalWS)
            {
                float y = dot(originalWS - _FinaleCenter.xyz, _FinaleUp.xyz);
                float wave = 0.5 + 0.5 * cos(y * 4.6 - _FinaleClock * 2.1 + _FinalePhase * 2.094395);
                // Broad travelling envelopes, not rapid full-screen flashes.
                return 1.0 + saturate(_FinalePull) * (0.22 + 0.62 * pow(wave, 6.0));
            }

            float RandomValue(float2 position)
            {
                return frac(
                    sin(dot(position, float2(12.9898, 78.233)))
                    * 43758.5453);
            }

            float ValueNoise(float2 uv)
            {
                float2 cell = floor(uv);
                float2 localPosition = frac(uv);

                localPosition =
                    localPosition *
                    localPosition *
                    (3.0 - 2.0 * localPosition);

                float bottomLeft =
                    RandomValue(cell);

                float bottomRight =
                    RandomValue(cell + float2(1, 0));

                float topLeft =
                    RandomValue(cell + float2(0, 1));

                float topRight =
                    RandomValue(cell + float2(1, 1));

                float bottom =
                    lerp(
                        bottomLeft,
                        bottomRight,
                        localPosition.x);

                float top =
                    lerp(
                        topLeft,
                        topRight,
                        localPosition.x);

                return lerp(
                    bottom,
                    top,
                    localPosition.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS.xyz = UnityFlipSprite(input.positionOS.xyz, unity_SpriteProps.xy);

                output.positionHCS =
                    TransformObjectToHClip(input.positionOS.xyz);

                output.uv = input.uv;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                if (_FinalePull > 0.00001)
                    output.positionHCS = TransformWorldToHClip(FinalePosition(output.positionWS));
                output.color = input.color;

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 sampleUV = input.uv;
                if (_FinalePull > 0.00001) sampleUV = FinaleUV(sampleUV);
                half4 textureColor =
                    SAMPLE_TEXTURE2D(
                        _MainTex,
                        sampler_MainTex,
                        sampleUV);

                float brightness =
                    max(
                        textureColor.r,
                        max(textureColor.g, textureColor.b));

                float noise =
                    ValueNoise(input.uv * _NoiseScale);

                float dissolvePattern =
                    saturate(
                        brightness * (1.0 - _NoiseAmount) +
                        noise * _NoiseAmount);

                float cutoff = 1.0 - _Reveal;
                float softness = max(_Softness, 0.001);

                float visiblePart =
                    smoothstep(
                        cutoff - softness,
                        cutoff + softness,
                        dissolvePattern);

                float energyEdge =
                    1.0 -
                    smoothstep(
                        0.0,
                        softness * 2.0,
                        abs(dissolvePattern - cutoff));

                energyEdge *= visiblePart;
                if (_UseSpatialReveal > 0.5)
                {
                    float growth = distance(input.positionWS, _OriginWorld.xyz) / max(0.01, _RevealSpan) + (noise - 0.5) * 0.04;
                    visiblePart = 1.0 - smoothstep(_Reveal - softness, _Reveal + softness, growth);
                    energyEdge = (1.0 - smoothstep(0.0, softness * 1.5, abs(growth - _Reveal))) * visiblePart;
                }

                half4 combinedTint =
                    _Color * input.color;

                half3 crackColor =
                    textureColor.rgb;

                crackColor +=
                    _EdgeColor.rgb *
                    energyEdge *
                    _EdgeIntensity *
                    textureColor.a;

                half4 finalColor;

                // Теперь Tint управляет и самой трещиной,
                // и яркой энергетической кромкой.
                finalColor.rgb =
                    crackColor * combinedTint.rgb;
                if (_FinalePull > 0.00001)
                    finalColor.rgb *= FinaleEnergy(input.positionWS);

                finalColor.a =
                    textureColor.a *
                    combinedTint.a *
                    visiblePart;

                clip(finalColor.a - 0.001);

                return finalColor;
            }

            ENDHLSL
        }
    }
}
