Shader "NeonVoid/CombatSurface"
{
    Properties
    {
        _CueColor ("Cue color", Color) = (0.3,0.9,0.9,1)
        _CueData ("Kind, phase, radius, reserved", Vector) = (0,0,0.13,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+3" }
        Pass
        {
            Name "CombatSurface"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _CueColor;
                float4 _CueData;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 world : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.local=input.positionOS.xyz;
                output.world=TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS=TransformWorldToHClip(output.world);
                output.normalWS=TransformObjectToWorldNormal(input.normalOS);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float kind=_CueData.x;
                float phase=saturate(_CueData.y);
                half3 color=_CueColor.rgb;
                if (kind < 2.5)
                {
                    // Normal, enemy and homing shots: solid bright core and colored edge.
                    float facing=saturate(dot(normalize(input.normalWS),
                        normalize(GetWorldSpaceViewDir(input.world))));
                    float core=smoothstep(0.24,0.88,facing);
                    if (kind>1.5)
                    {
                        float bands=step(0.68,frac((input.local.y+input.local.z)*5.0));
                        core=max(core,bands*0.5*phase);
                    }
                    return half4(lerp(color*1.35,half3(1.25,1.3,1.3),core*0.82),0.96);
                }
                if (kind < 3.5)
                {
                    float taper=1.0-smoothstep(0.40,0.50,abs(input.local.z));
                    return half4(lerp(color,half3(0.9,1,1),taper*0.82)*1.5,
                        phase*(0.40+taper*0.58));
                }
                float2 p=input.local.xz*2.0;
                float d=length(p);
                if (kind < 4.5)
                {
                    // Disc, with two concentric bands; returning disc shifts to a pale core.
                    float band=smoothstep(0.55,0.65,d)*(1.0-smoothstep(0.82,0.9,d));
                    float center=1.0-smoothstep(0.18,0.34,d);
                    color=lerp(color,half3(0.55,0.94,1),phase*0.65);
                    return half4(lerp(color,half3(0.95,0.9,1),max(band,center)*0.75)*1.3,0.95);
                }
                // Field: full radius outline and subdued fill, pulse follows the damage tick.
                float rim=smoothstep(0.86,0.96,d);
                float wave=1.0-smoothstep(0.045,0.11,abs(d-(1.0-phase)));
                float grid=step(0.86,frac((p.x+p.y)*5.0));
                return half4(lerp(color,half3(0.73,0.94,1),max(rim,wave*phase)*0.68)*1.25,
                    max(rim*0.8,0.10+grid*0.06+wave*phase*0.22));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
