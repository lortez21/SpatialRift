Shader "SpatialRift/PortalFinale/ReturnVeil"
{
    Properties
    {
        _Strength("Energy envelope", Range(0,1)) = 0
        _Clock("Sequence seconds", Float) = 0
        _Progress("Fold progression", Range(0,1)) = 0
        [HideInInspector] _Mode("Spatial skin / peripheral veil", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth test", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+150" }
        Pass
        {
            Name "ChromaticFold"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite Off
            ZTest [_ZTest]
            Blend SrcAlpha One
            // Preserve compositor alpha. The field adds light and never paints black
            // over the scene or obscures the real room behind passthrough.
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
                float _Strength, _Clock, _Progress, _Mode, _ZTest;
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half3 spectrum(float angle)
            {
                float3 weight = saturate(.5 + .5 * cos(angle + float3(.2, 2.294395, 4.388790)));
                weight *= weight;
                weight *= weight;
                weight /= max(weight.x + weight.y + weight.z, .001);
                return weight.x * half3(.04, .54, 1.15)
                     + weight.y * half3(.64, .12, .91)
                     + weight.z * half3(1.17, .015, .06);
            }
            float field(float angle, float radius, float clock)
            {
                // Continuous, seam-free flow: no random particles or texture tiles.
                return sin(angle * 3 + radius * 7 - clock * .65) * .046
                     + sin(angle * 5 - radius * 11 + clock * .43) * .022
                     + sin(angle * 9 + radius * 4 - clock * .3) * .009;
            }
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float angle, radius, edgeFade, energy;
                float clock = _Clock;
                if (_Mode > .5)
                {
                    angle = input.uv.x * 6.2831853;
                    radius = input.uv.y;
                    float warp = field(angle, radius, clock);
                    // Three broken, asymmetric folds slide outward during release.
                    // Their centres never describe a complete circular ring.
                    float centre = .24 + .16 * sin(angle * 2 + .6) + .30 * _Progress;
                    float d = radius - centre - warp;
                    float arc = smoothstep(-.35, .75, sin(angle * 3 - radius * 2 + .8));
                    float lip = exp2(-d * d * 3700) * arc;
                    float body = exp2(-d * d * 110) * arc * .18;
                    float d2 = radius - centre - .12 - warp * .6;
                    float sister = exp2(-d2 * d2 * 2200) * smoothstep(.1, .8, cos(angle * 4 + radius * 5)) * .31;
                    float threads = pow(saturate(.5 + .5 * sin(angle * 19 + radius * 33 + warp * 11 - clock * .8)), 12);
                    energy = lip * .52 + body + sister + threads * body * .32;
                    edgeFade = smoothstep(.015, .13, radius) * (1 - smoothstep(.82, 1, radius));
                }
                else
                {
                    float2 p = (input.uv - .5) * 2;
                    angle = atan2(p.y, p.x);
                    radius = length(p);
                    float warp = field(angle, radius, clock) * .36;
                    float d = radius - .78 - warp;
                    float arc = smoothstep(-.25, .85, sin(angle * 3 + radius * 4 - clock * .28));
                    float lip = exp2(-d * d * 16000) * arc;
                    float fold = exp2(-d * d * 680) * arc * .16;
                    float d2 = radius - .67 - warp * 1.4;
                    float fine = exp2(-d2 * d2 * 11000) * smoothstep(.2, .9, sin(angle * 5 - clock * .22)) * .23;
                    energy = lip * .5 + fold + fine;
                    edgeFade = 1 - smoothstep(.88, .98, max(abs(p.x), abs(p.y)));
                }
                half alpha = saturate(energy * edgeFade * _Strength);
                clip(alpha - .001);
                half3 color = spectrum(angle + _Progress * .9 + sin(radius * 4) * .18);
                // Restrained radiance, with independent red/blue/violet rather than
                // an overexposed white mix. Looks readable without relying on bloom.
                return half4(color, min(alpha, .43));
            }
            ENDHLSL
        }
    }
}
