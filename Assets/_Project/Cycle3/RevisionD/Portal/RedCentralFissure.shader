Shader "SpatialRift/RevisionD/RedCentralFissure"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite texture", 2D) = "white" {}
        [HDR] _Color("Crimson energy", Color) = (1,0.003,0.012,1)
        _Reveal("Reveal", Float) = -0.1
        _EdgeIntensity("Leading edge", Float) = 0
        _Aspect("Width / height", Float) = 0.24
        _CoreWidth("Filament width / height", Float) = 0.0017
        [HideInInspector] _UseSpatialReveal("Legacy reveal driver", Float) = 0
        [HideInInspector] _OriginWorld("Legacy origin", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+8" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Pass
        {
            Name "CrimsonFissure"
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _OriginWorld;
            float _Reveal, _EdgeIntensity, _Aspect, _CoreWidth, _UseSpatialReveal;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.uv=v.uv;
                o.color=v.color;
                return o;
            }

            // Fixed authored fracture: measured in fractions of the display height.
            // Sparse irregular bends retain the single central silhouette of the reference.
            float2 spine(int n)
            {
                if(n==0) return float2(0.000,0.000);
                if(n==1) return float2(-0.007,0.037);
                if(n==2) return float2(-0.014,0.106);
                if(n==3) return float2(-0.011,0.177);
                if(n==4) return float2(-0.014,0.219);
                if(n==5) return float2(-0.031,0.266);
                if(n==6) return float2(-0.024,0.291);
                if(n==7) return float2(-0.020,0.373);
                if(n==8) return float2(-0.022,0.432);
                if(n==9) return float2(-0.008,0.486);
                if(n==10) return float2(-0.004,0.550);
                if(n==11) return float2(0.005,0.573);
                if(n==12) return float2(0.000,0.652);
                if(n==13) return float2(0.005,0.742);
                if(n==14) return float2(0.001,0.851);
                if(n==15) return float2(-0.004,0.904);
                return float2(-0.024,0.976);
            }

            float segmentDistance(float2 p,float2 a,float2 b)
            {
                float2 d=b-a;
                float t=saturate(dot(p-a,d)/max(dot(d,d),0.000001));
                return length(p-a-d*t);
            }

            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p=float2((i.uv.x-0.5)*_Aspect,1-i.uv.y);
                float progress=saturate((_Reveal+0.1)/0.55);
                float d=2;
                [unroll] for(int n=0;n<16;n++)
                {
                    float2 a=spine(n), b=spine(n+1);
                    if(a.y<=progress)
                    {
                        // Reveal the line geometry itself. Its glow then ends in a
                        // round soft tip instead of a horizontal rectangular mask.
                        b=lerp(a,b,saturate((progress-a.y)/max(b.y-a.y,0.000001)));
                        d=min(d,segmentDistance(p,a,b));
                    }
                }
                float branches=2;
                if(progress>=0.266)
                {
                    branches=segmentDistance(p,spine(5),float2(-0.050,0.286));
                    branches=min(branches,segmentDistance(p,float2(-0.050,0.286),float2(-0.055,0.314)));
                }
                if(progress>=0.486)
                {
                    branches=min(branches,segmentDistance(p,spine(9),float2(0.022,0.465)));
                    branches=min(branches,segmentDistance(p,float2(0.022,0.465),float2(0.030,0.443)));
                }
                if(progress>=0.851) branches=min(branches,segmentDistance(p,spine(14),float2(0.022,0.872)));

                float visible=step(0.0001,progress);
                // The final endpoint is inside the quad; fade its outer halo gently
                // before the bottom UV edge so the sprite boundary remains invisible.
                visible*=smoothstep(0,0.022,i.uv.y);
                float aa=max(fwidth(d),0.00025);
                float width=_CoreWidth*(0.90+0.12*sin(p.y*119.0));
                float core=1-smoothstep(width-aa,width+aa,d);
                float filament=1-smoothstep(width*0.3-aa*0.6,width*0.3+aa*0.6,d);
                float halo=exp2(-d/0.0054)*0.22+exp2(-d/0.018)*0.035;
                float branchCore=1-smoothstep(width*0.42-aa,width*0.42+aa,branches);
                float branchGlow=exp2(-branches/0.003)*0.07;
                float tip=exp2(-abs(p.y-progress)*100)*(1-step(0.999,progress));
                float movingCharge=0.95+0.05*sin(p.y*32.0-_Time.y*1.2);
                half3 red=_Color.rgb*(core*1.25+halo+branchCore*0.26+branchGlow)*movingCharge;
                // The fine inner filament is rose-red, never a broad white/orange stripe.
                red+=half3(0.24,0.020,0.027)*filament;
                red+=_Color.rgb*tip*min(_EdgeIntensity,4)*0.12*(core+halo);
                red*=visible*saturate(_Color.a)*i.color.a;
                return half4(red,0);
            }
            ENDHLSL
        }
    }
}
