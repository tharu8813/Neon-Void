Shader "NeonVoid/BossTelegraph"
{
    Properties
    {
        _OriginFacing ("Origin and facing XZ", Vector) = (0,0,0,1)
        _ShapeData ("Shape, range, width, inner radius", Vector) = (0,1,1,0)
        _WarningData ("Cos half angle, safe cutout, progress, gimmick", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Name "BossTelegraph"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _OriginFacing;
                float4 _ShapeData;
                float4 _WarningData;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 worldXZ : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.worldXZ = world.xz;
                return output;
            }

            // Mirrors ConeTargeting and LineTargeting. Positive margin is danger.
            // Keep boundary calculations tied to the same captured pattern parameters.
            float ShapeMargin(float2 offset)
            {
                float shape = _ShapeData.x;
                float range = _ShapeData.y;
                float width = _ShapeData.z;
                float inner = _ShapeData.w;
                float d = length(offset);
                float radial = range - d;
                float2 facing = _OriginFacing.zw;
                float facingSq = dot(facing, facing);
                float margin;
                if (shape < 0.5)
                {
                    if (dot(offset, offset) <= 1e-8 || facingSq <= 1e-8)
                        margin = radial;
                    else
                    {
                        float cosine = dot(facing * rsqrt(facingSq), offset / d);
                        margin = min(radial, (cosine - _WarningData.x + 1e-5) * d);
                    }
                }
                else if (shape < 1.5)
                {
                    if (dot(offset, offset) <= 1e-8)
                        margin = min(range, width);
                    else if (facingSq <= 1e-8)
                        margin = width - d;
                    else
                    {
                        float2 f = facing * rsqrt(facingSq);
                        float along = dot(offset, f);
                        float across = abs(offset.x * f.y - offset.y * f.x);
                        margin = min(min(along, range - along), width - across);
                    }
                }
                else
                    margin = inner > 0 ? min(radial, d - inner) : radial;

                return _WarningData.y > 0.5 ? min(radial, -margin) : margin;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 offset = input.worldXZ - _OriginFacing.xy;
                float margin = ShapeMargin(offset);
                clip(margin);
                float border = 1.0 - smoothstep(0.06, 0.18, margin);
                float progress = saturate(_WarningData.z);
                float stripes = step(0.76, frac((offset.x + offset.y) * 1.6));
                float gimmick = _WarningData.w;
                // Regional warnings use crosshatch; ordinary attacks use single stripes.
                stripes = max(stripes, gimmick * step(0.76, frac((offset.x - offset.y) * 1.6)));
                half3 baseColor = lerp(half3(1.0, 0.36, 0.09), half3(0.86, 0.29, 1.0), gimmick);
                half3 color = lerp(baseColor, half3(1.0, 0.95, 0.78), max(border, stripes * 0.45));
                // The last fifth of the warning flares, so the moment to move is visible.
                color *= 1.0 + 0.55 * border + 0.45 * smoothstep(0.8, 1.0, progress);
                float opacity = max(border * 0.98, 0.18 + progress * 0.42 + stripes * 0.16);
                return half4(color, opacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
