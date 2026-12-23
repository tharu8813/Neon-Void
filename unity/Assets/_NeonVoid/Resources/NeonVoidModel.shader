Shader "NeonVoid/Model"
{
    // Vertex colour rgb is the surface; alpha is how much of it glows. Faces are flat shaded from
    // screen derivatives, so generated meshes need no normals.
    Properties
    {
        _GlowTint ("Glow tint", Color) = (1,1,1,1)
        _GlowBoost ("Glow boost", Float) = 1.7
        _FlashColor ("Flash colour", Color) = (1,1,1,1)
        _Flash ("Hit flash", Range(0,1)) = 0
        _Charge ("Attack wind-up", Range(0,1)) = 0
        _Dissolve ("Dissolve", Range(0,1)) = 0
        _RimColor ("Rim", Color) = (0.30,0.45,0.70,1)
        _Hologram ("Hologram", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _GlowTint;
            half4 _FlashColor;
            half4 _RimColor;
            float _GlowBoost;
            float _Flash;
            float _Charge;
            float _Dissolve;
            float _Hologram;
        CBUFFER_END
        float Hash3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
        // Blocky on purpose: a virus breaks into cells of data, not into smoke.
        float DissolveMargin(float3 local) { return Hash3(floor(local * 9.0) + 0.5) - _Dissolve * 1.02; }
        ENDHLSL
        Pass
        {
            Name "Model"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                half4 color : COLOR;
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.local = input.positionOS.xyz;
                o.world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                o.color = input.color;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float margin = 1.0;
                if (_Dissolve > 0.001) { margin = DissolveMargin(i.local); clip(margin); }
                float3 normal = normalize(cross(ddy(i.world), ddx(i.world)));
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                normal = dot(normal, view) < 0.0 ? -normal : normal;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half facing = saturate(dot(normal, sun.direction));
                half3 body = i.color.rgb * (0.58 + 0.30 * saturate(normal.y) +
                    0.75 * facing * lerp(0.35, 1.0, sun.shadowAttenuation));
                half rim = pow(1.0 - saturate(dot(normal, view)), 2.5);
                body += _RimColor.rgb * rim * 0.55;
                half3 glow = i.color.rgb * _GlowTint.rgb * _GlowBoost;
                half3 color = lerp(body, glow, i.color.a);
                // Wind-up heats the whole body toward the warning colour.
                half3 hot = half3(1.0, 0.45, 0.16);
                color = lerp(color, hot * (1.2 + i.color.a), _Charge * (0.25 + 0.5 * i.color.a));
                color = lerp(color, _FlashColor.rgb * 1.15, _Flash * 0.55);
                if (_Dissolve > 0.001)
                    color = lerp(_GlowTint.rgb * half3(1.4, 1.2, 1.5), color, smoothstep(0.0, 0.14, margin));
                if (_Hologram > 0.001)
                {
                    float scan = 0.82 + 0.18 * sin(i.world.y * 42.0 - _Time.y * 5.0);
                    color = lerp(color, (i.color.rgb * 0.9 + rim * _GlowTint.rgb * 0.8) * scan, _Hologram);
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct ShadowOut { float4 positionCS : SV_POSITION; float3 local : TEXCOORD0; };
            ShadowOut ShadowVert(float4 positionOS : POSITION)
            {
                ShadowOut o;
                o.local = positionOS.xyz;
                float3 world = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(world, _LightDirection, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 ShadowFrag(ShadowOut i) : SV_Target
            {
                if (_Dissolve > 0.001) clip(DissolveMargin(i.local));
                return 0;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
