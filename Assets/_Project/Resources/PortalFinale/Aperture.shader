Shader "SpatialRift/PortalFinale/Aperture"
{
    Properties
    {
        [HDR] _Color("Energy", Color) = (0.1,0.7,1.2,1)
        _Opening("Opening", Range(0,1)) = 0
        _Convergence("Convergence", Range(0,1)) = 0
        _Clock("Sequence clock", Float) = 0
        [HideInInspector] _Mode("Surface or filament", Float) = 0
        [HideInInspector] _RibbonCore("Filament core", Float) = 0
        [HideInInspector] _ZWrite("Interior depth write", Float) = 0
        [HideInInspector] _ColorMask("Color mask", Float) = 15
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" }
        Pass
        {
            Name "DepthAndFilaments"
            Cull Off
            ZWrite [_ZWrite]
            ColorMask [_ColorMask]
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 positionWS:TEXCOORD1; half4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Opening, _Convergence, _Clock, _Mode, _RibbonCore, _ZWrite, _ColorMask;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.positionWS=TransformObjectToWorld(v.positionOS.xyz);
                o.uv=v.uv;
                o.color=v.color;
                return o;
            }

            float hash21(float2 p)
            {
                p=frac(p*float2(123.34,456.21));
                p+=dot(p,p+45.32);
                return frac(p.x*p.y);
            }
            float noise21(float2 p)
            {
                // Analytic, continuously differentiable field: no lattice cells or
                // floor/frac discontinuities can leak through driver optimizations.
                float a=sin(p.x*1.17+p.y*0.63);
                float b=sin(p.x*0.47-p.y*1.31+sin(p.x*0.72)*0.65);
                float c=sin(p.x*1.89+p.y*1.71+1.4);
                return saturate(0.5+0.22*a+0.17*b+0.09*c);
            }
            half3 spectrum(float angle, float clock)
            {
                // Three independently readable energies. Their overlaps stay chromatic.
                float3 w=saturate(0.5+0.5*cos(angle+float3(0,2.094395,4.188790)+clock*0.19));
                w=w*w*w;
                w/=max(dot(w,1.0.xxx),0.001);
                return w.x*half3(0.045,0.72,1.45)+w.y*half3(0.77,0.23,1.18)+w.z*half3(1.65,0.008,0.045);
            }

            half3 recessedLayer(float2 q, float2 parallax, float depth, float radius, float clock)
            {
                // Off-axis lips recede toward a black vanishing point. Broad, dark walls
                // and interrupted light catches replace the previous radial web pattern.
                float2 p=q+parallax*depth-float2(0.075,-0.09)*depth;
                p.x+=sin(p.y*3.4+depth*2.1)*0.035*depth;
                float angle=atan2(p.y,p.x);
                float shape=radius+(sin(angle*3+depth*2.3)*0.025+sin(angle*5-depth)*0.013)*radius;
                float dist=length(p)-shape;
                float surface=exp2(-abs(dist)*lerp(16,34,depth));
                float lip=exp2(-abs(dist+0.008)*lerp(85,140,depth));
                float noise=noise21(p*9+float2(depth*6,clock*0.013));
                float arc=smoothstep(-0.18,0.65,sin(angle*2-depth*1.8+noise*1.5));
                float catches=arc*(0.35+0.65*noise);
                half3 color=spectrum(angle+depth*1.7,clock);
                half3 wall=lerp(half3(0.004,0.009,0.016),color*0.028,catches);
                return wall*surface+color*lip*catches*lerp(0.095,0.018,saturate(depth*0.6));
            }

            half4 frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if(_Mode>0.5 && _Mode<1.5)
                {
                    float across=abs(i.uv.y*2-1);
                    float filament=exp2(-across*across*lerp(7,3,_RibbonCore));
                    float packet=pow(saturate(0.5+0.5*sin(i.uv.x*24-_Clock*10)),12);
                    float travel=0.26+1.10*packet;
                    half3 energy=_Color.rgb*(lerp(0.55,1.1,_RibbonCore)*travel);
                    energy+=half3(0.30,0.31,0.33)*_RibbonCore*filament*packet;
                    half alpha=filament*_Convergence*lerp(0.24,0.95,_RibbonCore)*i.color.a;
                    clip(alpha-0.003);
                    return half4(energy,alpha);
                }

                float clock=_Clock;
                float opening=saturate(_Opening);
                float2 p=(i.uv-0.5)*2*float2(1.22,1.15);
                float breadth=lerp(0.012,1,smoothstep(0.04,0.96,opening));
                float height=lerp(0.16,1,smoothstep(0,0.70,opening));
                float2 q=p/float2(breadth,height);
                float angle=atan2(q.y,q.x);
                float radius=length(q);
                float side=abs(cos(angle));
                float asymmetric=sin(angle*3+0.6)*0.040*side*side+sin(angle*5-1.3)*0.014*side;
                float ripple=sin(angle*13+clock*0.75)*0.0035+sin(angle*31-clock*1.1)*0.0015;
                float contour=radius-(0.925+asymmetric+ripple);
                if(_Mode>1.5)
                {
                    clip(opening-0.001);
                    clip(-contour-0.006);
                    return 0;
                }
                float fine=sin(angle*47+clock*4.2)*0.0022+sin(angle*89-clock*2.9)*0.0012;
                float edge=abs(contour+fine);
                float arcNoise=noise21(q*13+float2(clock*0.10,-clock*0.08));
                float arcGate=0.22+0.78*smoothstep(0.29,0.67,arcNoise);
                float filament=exp2(-edge*edge*135000)*arcGate;
                float sisterDistance=contour+0.013+sin(angle*17-clock)*0.005;
                float sister=exp2(-sisterDistance*sisterDistance*85000)*0.30*smoothstep(0.47,0.66,arcNoise);
                float corona=exp2(-abs(contour)*100)*0.115;
                float interior=1-smoothstep(-0.015,0.003,contour);

                // View-dependent offset on deeper layers gives binocular parallax without raymarching.
                float3 viewOS=TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(i.positionWS));
                float2 parallax=clamp(viewOS.xy/max(abs(viewOS.z),0.35),-1.2,1.2)*0.19;
                half3 depthColor=half3(0.00035,0.0007,0.0013);
                depthColor+=recessedLayer(q,parallax,0.25,0.83,clock);
                depthColor+=recessedLayer(q,parallax,0.80,0.62,clock);
                depthColor+=recessedLayer(q,parallax,1.35,0.40,clock);
                // Only a few narrow wall folds remain, with a large truly dark central void.
                float2 deep=q+parallax*0.6-float2(0.05,-0.06);
                float deepRadius=length(deep);
                float deepAngle=atan2(deep.y,deep.x);
                float field=noise21(deep*6+float2(clock*0.011,0));
                float wallFold=pow(saturate(sin(deepAngle*2+deepRadius*5+field*1.9-clock*0.13)),22);
                float walls=smoothstep(0.35,0.62,deepRadius)*(1-smoothstep(0.83,0.93,deepRadius));
                depthColor+=spectrum(deepAngle+deepRadius*2,clock)*wallFold*walls*0.035;

                half3 edgeColor=spectrum(angle,clock);
                half3 rim=edgeColor*(filament*1.08+sister*0.8+corona);
                rim+=half3(0.26,0.30,0.34)*filament*0.16;
                half3 color=depthColor*interior+rim;
                float alpha=max(interior, saturate((filament+sister+corona)*0.9));
                alpha*=smoothstep(0,0.035,opening);
                // Fade before the mesh boundary: no visible rectangular quad.
                alpha*=1-smoothstep(0.97,1,min(1,max(abs(p.x)/1.22,abs(p.y)/1.15)));
                clip(alpha-0.002);
                return half4(color,alpha);
            }
            ENDHLSL
        }
    }
}
