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
            CBUFFER_END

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
                output.color = input.color;

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 textureColor =
                    SAMPLE_TEXTURE2D(
                        _MainTex,
                        sampler_MainTex,
                        input.uv);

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
