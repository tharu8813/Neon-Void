Shader "NeonVoid/TerrainTheme"
{
    Properties
    {
        _BaseColor ("Base", Color) = (0.1,0.1,0.1,1)
        _AccentColor ("Accent", Color) = (0.3,0.2,0.2,1)
        _SecondaryColor ("Secondary", Color) = (0.2,0.2,0.2,1)
        _AreaOriginCell ("World origin and cell size", Vector) = (0,0,0,4)
        _Motif ("Hardware motif", Float) = 0
        _Wall ("Wall", Float) = 0
        _WallHeight ("Wall height in world units", Float) = 3
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "TerrainTheme"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _AccentColor;
                half4 _SecondaryColor;
                float4 _AreaOriginCell;
                float _Motif;
                float _Wall;
                float _WallHeight;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0;
                half3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float Band(float value, float center, float width)
            {
                float aa = max(fwidth(value), 0.001);
                return 1.0 - smoothstep(width, width + aa, abs(value - center));
            }

            float Periodic(float value, float width)
            {
                float aa = max(fwidth(value), 0.001);
                return (1.0 - smoothstep(width, width + aa, abs(frac(value + 0.5) - 0.5)))
                    * (1.0 - smoothstep(0.20, 0.55, aa));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = (input.world - _AreaOriginCell.xyz) / _AreaOriginCell.w;
                float3 normal = normalize(input.normalWS);
                // World coordinates continue seamlessly across merged slab boundaries.
                float2 uv = p.xz - 0.5;
                if (abs(normal.y) < 0.5)
                    uv = float2((abs(normal.x) > 0.5 ? p.z : p.x) - 0.5, p.y);
                float2 tile = frac(uv + 0.5) - 0.5;
                float seam = max(Periodic(uv.x + 0.5, 0.009), Periodic(uv.y + 0.5, 0.009));
                float motif = 0.0;
                float trim = 0.0;

                if (_Motif < 0.5)
                {
                    // CPU: groups of parallel heatsink fins.
                    motif = Periodic(uv.x * 5.0, 0.08) * (1.0 - smoothstep(0.30, 0.42, abs(tile.y)));
                    trim = Band(abs(tile.y), 0.40, 0.018);
                }
                else if (_Motif < 1.5)
                {
                    // GPU: raster cells and diagonal render-queue buses.
                    motif = max(Periodic(uv.x * 3.0, 0.04), Periodic(uv.y * 3.0, 0.04)) * 0.6;
                    trim = Periodic((uv.x + uv.y) * 0.5, 0.025);
                }
                else if (_Motif < 2.5)
                {
                    // RAM: page blocks and contact pins.
                    float2 block = abs(frac(uv * float2(2.0, 3.0)) - 0.5);
                    motif = (1.0 - smoothstep(0.32, 0.39, block.x)) *
                            (1.0 - smoothstep(0.30, 0.38, block.y));
                    trim = Band(abs(tile.x), 0.43, 0.018) * Periodic(uv.y * 8.0, 0.18);
                }
                else if (_Motif < 3.5)
                {
                    // SSD: continuous twin IO rails and cross ties.
                    motif = max(Band(tile.x, -0.24, 0.022), Band(tile.x, 0.24, 0.022));
                    trim = Periodic(uv.y * 4.0, 0.045) * (1.0 - smoothstep(0.24, 0.30, abs(tile.x)));
                }
                else
                {
                    // HDD: concentric platter tracks and sector marks.
                    float d = length(tile);
                    motif = Periodic(d * 8.0, 0.06) * (1.0 - smoothstep(0.40, 0.46, d));
                    trim = Band(d, 0.43, 0.018) + Band(d, 0.10, 0.012);
                }

                // Large-scale panels and thin bevels add depth without animation or lights.
                // All color stays muted so actual combat telegraphs remain the brightest marks.
                float edge = max(abs(tile.x), abs(tile.y));
                float bevel = Band(edge, 0.455, 0.016);
                float inset = smoothstep(0.34, 0.48, edge);
                float panel = 0.5 + 0.5 * sin(floor(uv.x + 0.5) * 2.17 + floor(uv.y + 0.5) * 1.37);
                half3 color = lerp(_BaseColor.rgb, _AccentColor.rgb, saturate(motif) * 0.34);
                color = lerp(color, _SecondaryColor.rgb, saturate(trim) * 0.34);
                color *= lerp(0.92, 1.07, panel) * (1.0 - inset * 0.14);
                color = lerp(color, _SecondaryColor.rgb, bevel * 0.24);
                color *= 1.0 - seam * 0.35;
                if (_Wall > 0.5)
                {
                    float h = saturate((input.world.y - _AreaOriginCell.y) / max(0.01, _WallHeight));
                    float top = step(0.5, abs(normal.y));
                    float rim = max(Band(h, 0.08, 0.025), Band(h, 0.88, 0.027));
                    color = lerp(color, _AccentColor.rgb, rim * 0.42 * (1.0 - top));
                    color *= lerp(0.68 + h * 0.35, 1.16, top);
                    color = lerp(color, _SecondaryColor.rgb, top * bevel * 0.32);
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
