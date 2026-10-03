// Spatial Rift — head-locked comfort overlay (darkening, cool tint, peripheral vignette, fade to black).
// Rendered on a small inside-out sphere parented to the camera (the camera itself is never moved).
// Premultiplied alpha: on Quest the eye-buffer alpha darkens passthrough; true passthrough desaturation
// is not available on the OpenXR/ARFoundation path, so a cool dim tint is used instead.
Shader "SpatialRift/ComfortOverlay"
{
    Properties
    {
        _Tint     ("Tint", Color) = (0.02, 0.025, 0.06, 1)
        _Darken   ("Darken", Range(0, 1)) = 0
        _Vignette ("Vignette", Range(0, 1)) = 0
        _Inner    ("Vignette inner angle", Float) = 22
        _Outer    ("Vignette outer angle", Float) = 55
        _Black    ("Black", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Overlay+100" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "ComfortOverlay"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Darken, _Vignette, _Inner, _Outer, _Black;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirOS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dirOS = v.positionOS.xyz; // sphere is centred on the head; +Z = camera forward
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirOS);
                float angle = degrees(acos(clamp(d.z, -1.0, 1.0)));
                float vig = smoothstep(_Inner, _Outer, angle) * _Vignette;
                float a = saturate(_Darken + vig * (1.0 - _Darken));
                a = lerp(a, 1.0, saturate(_Black));
                half3 c = _Tint.rgb * a * (1.0 - saturate(_Black));
                return half4(c, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
