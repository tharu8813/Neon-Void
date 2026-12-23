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
        _VisualWallHeight ("Drawn wall height in world units", Float) = 1.5
        _NeonColor ("Neon", Color) = (0.3,0.8,1,1)
        _Motion ("Animate", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _AccentColor;
            half4 _SecondaryColor;
            float4 _AreaOriginCell;
            float _Motif;
            float _Wall;
            float _WallHeight;
            float _VisualWallHeight;
            half4 _NeonColor;
            float _Motion;
        CBUFFER_END
        // The collider keeps its full height; only the picture is lowered, so a tilted camera
        // never loses an actor standing behind a wall.
        float3 DrawnPosition(float3 world)
        {
            if (_Wall > 0.5)
                world.y = _AreaOriginCell.y + (world.y - _AreaOriginCell.y) *
                    (_VisualWallHeight / max(0.01, _WallHeight));
            return world;
        }
        ENDHLSL
        Pass
        {
            Name "TerrainTheme"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0;
                half3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = DrawnPosition(TransformObjectToWorld(input.positionOS.xyz));
                output.positionCS = TransformWorldToHClip(output.world);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float Band(float value, float center, float width)
            {
                float aa = max(fwidth(value), 0.001);
                return 1.0 - smoothstep(width, width + aa, abs(value - center));
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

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
                float glow = 0.0;
                float time = _Time.y * _Motion;
                float2 tileId = floor(uv + 0.5);
                float hash = Hash(tileId);

                if (_Motif < 0.5)
                {
                    // CPU: groups of parallel heatsink fins.
                    motif = Periodic(uv.x * 5.0, 0.08) * (1.0 - smoothstep(0.30, 0.42, abs(tile.y)));
                    trim = Band(abs(tile.y), 0.40, 0.018);
                    // Heat breathing through a few of the fins.
                    glow = motif * step(0.78, hash) * (0.45 + 0.55 * sin(time * 1.3 + hash * 30.0));
                }
                else if (_Motif < 1.5)
                {
                    // GPU: raster cells and diagonal render-queue buses.
                    motif = max(Periodic(uv.x * 3.0, 0.04), Periodic(uv.y * 3.0, 0.04)) * 0.6;
                    trim = Periodic((uv.x + uv.y) * 0.5, 0.025);
                    // Pixels lighting up in scan order.
                    float2 px = floor(uv * 3.0);
                    float lit = Hash(px + floor(time * 0.8 + Hash(px) * 6.0));
                    glow = step(0.955, lit) * (1.0 - smoothstep(0.30, 0.42, max(abs(frac(uv.x * 3.0) - 0.5), abs(frac(uv.y * 3.0) - 0.5))));
                }
                else if (_Motif < 2.5)
                {
                    // RAM: page blocks and contact pins.
                    float2 block = abs(frac(uv * float2(2.0, 3.0)) - 0.5);
                    motif = (1.0 - smoothstep(0.32, 0.39, block.x)) *
                            (1.0 - smoothstep(0.30, 0.38, block.y));
                    trim = Band(abs(tile.x), 0.43, 0.018) * Periodic(uv.y * 8.0, 0.18);
                    // A page being written: one row of blocks filling at a time.
                    float row = floor(uv.y * 3.0);
                    glow = motif * step(0.9, Hash(float2(row, floor(time * 0.5)))) * step(frac(uv.x * 0.25), frac(time * 0.5)) * 0.8;
                }
                else if (_Motif < 3.5)
                {
                    // SSD: continuous twin IO rails and cross ties.
                    motif = max(Band(tile.x, -0.24, 0.022), Band(tile.x, 0.24, 0.022));
                    trim = Periodic(uv.y * 4.0, 0.045) * (1.0 - smoothstep(0.24, 0.30, abs(tile.x)));
                    // IO packets streaming along the rails.
                    float lane = Hash(float2(tileId.x, 7.0));
                    float run = frac(uv.y * 0.16 - time * (0.22 + lane * 0.25) + lane);
                    glow = motif * smoothstep(0.80, 1.0, run);
                }
                else if (_Motif < 4.5)
                {
                    // HDD: concentric platter tracks and sector marks.
                    float d = length(tile);
                    // One platter spans three tiles: one per tile read as polka dots.
                    float2 wide = (frac(uv / 3.0 + 0.5) - 0.5);
                    d = length(wide);
                    tile = wide;
                    hash = Hash(floor(uv / 3.0 + 0.5));
                    motif = Periodic(d * 12.0, 0.05) * (1.0 - smoothstep(0.42, 0.46, d)) * 0.55;
                    trim = Band(d, 0.45, 0.008) + Band(d, 0.10, 0.008);
                    // A read head sweeping its sector.
                    float a = atan2(tile.y, tile.x) / 6.2831853 + 0.5;
                    glow = motif * smoothstep(0.86, 1.0, frac(a - time * 0.22 + hash)) * step(0.55, hash);
                }

                else if (_Motif < 5.5)
                {
                    // Hub deck: a hexagonal lattice with a slow outward pulse.
                    float2 hexScale = float2(1.0, 1.7320508);
                    float2 h0 = (frac(uv / hexScale) - 0.5) * hexScale;
                    float2 h1 = (frac(uv / hexScale + 0.5) - 0.5) * hexScale;
                    float2 cell = dot(h0, h0) < dot(h1, h1) ? h0 : h1;
                    float2 q = abs(cell);
                    float edgeDistance = 0.5 - max(q.x, dot(q, float2(0.5, 0.8660254)));
                    float aa = max(fwidth(edgeDistance), 0.001);
                    trim = 1.0 - smoothstep(0.012, 0.012 + aa, edgeDistance);
                    float reach = length(uv - cell);
                    glow = (trim * 0.65 + 0.16) * smoothstep(0.80, 1.0, sin(reach * 0.9 - time * 0.9) * 0.5 + 0.5);
                    seam = 0.0;
                }
                else
                {
                    // Motherboard: traces with vias, and current moving outward along them.
                    float2 g = uv * 2.0;
                    float2 id = floor(g);
                    float pick = Hash(id * 0.5 + 3.0);
                    float2 f = frac(g) - 0.5;
                    float along = pick > 0.5 ? f.x : f.y;
                    float across = pick > 0.5 ? f.y : f.x;
                    float aa = max(fwidth(g.x), 0.001);
                    motif = (1.0 - smoothstep(0.05, 0.05 + aa, abs(across))) * step(0.25, pick);
                    float via = length(f);
                    trim = Band(via, 0.17, 0.03) * step(0.78, Hash(id + 11.0));
                    motif *= step(0.2, via);
                    float current = frac((pick > 0.5 ? g.x : g.y) * 0.10 - time * 0.30 + Hash(float2(pick > 0.5 ? id.y : id.x, 5.0)));
                    glow = motif * smoothstep(0.90, 1.0, current) + trim * 0.18;
                    seam = 0.0;
                }

                // Large-scale panels and thin bevels add depth without animation or lights.
                // All color stays muted so actual combat telegraphs remain the brightest marks.
                float2 square = abs(frac(uv + 0.5) - 0.5);
                float edge = max(square.x, square.y);
                float deck = step(4.5, _Motif);
                float bevel = Band(edge, 0.455, 0.016) * (1.0 - deck);
                float inset = smoothstep(0.34, 0.48, edge) * (1.0 - deck);
                float panel = 0.5 + 0.5 * sin(floor(uv.x + 0.5) * 2.17 + floor(uv.y + 0.5) * 1.37);
                half3 color = lerp(_BaseColor.rgb, _AccentColor.rgb, saturate(motif) * 0.34);
                color = lerp(color, _SecondaryColor.rgb, saturate(trim) * 0.34);
                color *= lerp(0.92, 1.07, panel) * (1.0 - inset * 0.14);
                color = lerp(color, _SecondaryColor.rgb, bevel * 0.24);
                color *= 1.0 - seam * 0.35;
                // Slow large patches keep a long corridor from reading as wallpaper.
                float swell = sin(p.x * 0.37 + 1.3) * sin(p.z * 0.31 + 0.7);
                color *= 1.0 + swell * 0.10;
                if (_Wall > 0.5)
                {
                    float h = saturate((input.world.y - _AreaOriginCell.y) / max(0.01, _WallHeight));
                    float top = step(0.5, abs(normal.y));
                    float rim = max(Band(h, 0.08, 0.025), Band(h, 0.88, 0.027));
                    color = lerp(color, _AccentColor.rgb, rim * 0.42 * (1.0 - top));
                    color *= lerp(0.62 + h * 0.45, 0.80, top);
                    // The top of a wall is out of bounds: it drops back so the floor reads first.
                    color *= lerp(1.0, 0.42, top);
                    glow *= 0.12;
                }

                Light sun = GetMainLight(TransformWorldToShadowCoord(input.world));
                half facing = saturate(dot(normal, sun.direction));
                half shade = lerp(0.42, 1.0, sun.shadowAttenuation);
                half3 lit = color * (0.92 + 0.62 * facing) * shade;
                // Below the telegraphs' brightness on purpose: warnings stay the loudest marks.
                lit += _NeonColor.rgb * saturate(glow) * 0.34;
                return half4(lit, 1);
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
            Cull Back
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct ShadowIn { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 ShadowVert(ShadowIn input) : SV_POSITION
            {
                float3 world = DrawnPosition(TransformObjectToWorld(input.positionOS.xyz));
                float4 clip = TransformWorldToHClip(ApplyShadowBias(world,
                    TransformObjectToWorldNormal(input.normalOS), _LightDirection));
                #if UNITY_REVERSED_Z
                    clip.z = min(clip.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    clip.z = max(clip.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return clip;
            }
            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
