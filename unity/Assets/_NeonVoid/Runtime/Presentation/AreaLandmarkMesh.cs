using System;
using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Deterministic wall-cap landmarks; no combat or layout mutation.</summary>
    public static class AreaLandmarkMesh
    {
        public const int MaxLandmarks = 24;
        public const float MaxHalfFootprint = 0.40f;
        public const float MaxHeight = 0.24f;
        public const int MaxVertices = 10000;

        public static List<AreaCell> SelectCells(AreaGrid grid)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            var candidates = new List<AreaCell>();
            for (int z = 0; z < grid.Height; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    var cell = new AreaCell(x, z);
                    if (!grid.IsWalkable(cell) && AreaTerrain.TouchesFloor(grid, cell))
                        candidates.Add(cell);
                }
            var result = new List<AreaCell>();
            int count = Mathf.Min(MaxLandmarks, candidates.Count);
            // Evenly sample the ordered list; no calls to any gameplay RNG.
            for (int i = 0; i < count; i++)
                result.Add(candidates[(int)((long)i * candidates.Count / count)]);
            return result;
        }

        /// <summary>World-aligned mesh relative to the supplied area origin.</summary>
        public static Mesh Build(AreaLayout layout, float wallHeight, IReadOnlyList<AreaCell> cells)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Count > MaxLandmarks) throw new ArgumentOutOfRangeException(nameof(cells));
            var theme = AreaTerrainTheme.For(layout.Spec.Hardware);
            var g = new Geometry();
            float unit = layout.CellSizeUnits;
            // Keep the additions low even if future maps use large cells.
            float vertical = Mathf.Min(unit, 2f);
            foreach (AreaCell cell in cells)
            {
                if (!layout.Grid.InBounds(cell) || layout.Grid.IsWalkable(cell) ||
                    !AreaTerrain.TouchesFloor(layout.Grid, cell))
                    throw new ArgumentException("Landmark must be on an existing wall cell.", nameof(cells));

                g.Origin = layout.WorldPositionOf(cell) + Vector3.up * (wallHeight + 0.002f);
                g.Scale = new Vector3(unit, vertical, unit);
                Color baseColor = Color.Lerp(theme.Wall, theme.Secondary, 0.35f);
                Color accent = Color.Lerp(theme.Wall, theme.Accent, 0.65f);
                Color secondary = Color.Lerp(theme.Wall, theme.Secondary, 0.75f);
                g.Box(0, 0.025f, 0, 0.76f, 0.05f, 0.76f, baseColor);
                switch (theme.Motif)
                {
                    case AreaTerrainMotif.HeatSink:
                        for (int i = -2; i <= 2; i++)
                            g.Box(i * 0.125f, 0.14f, 0, 0.055f, 0.18f, 0.60f,
                                i == 0 ? accent : secondary);
                        break;
                    case AreaTerrainMotif.Raster:
                        g.Box(0, 0.085f, 0, 0.61f, 0.07f, 0.61f, secondary);
                        g.Box(0, 0.15f, 0, 0.44f, 0.06f, 0.44f, accent);
                        g.Box(0, 0.20f, 0, 0.23f, 0.04f, 0.23f, secondary);
                        for (int i = -1; i <= 1; i++)
                        {
                            g.Box(i * 0.19f, 0.078f, -0.32f, 0.04f, 0.055f, 0.10f, accent);
                            g.Box(i * 0.19f, 0.078f, 0.32f, 0.04f, 0.055f, 0.10f, accent);
                        }
                        break;
                    case AreaTerrainMotif.MemoryPages:
                        for (int i = -1; i <= 1; i++)
                        {
                            float h = i == 0 ? 0.18f : 0.12f;
                            g.Box(i * 0.22f, 0.05f + h / 2f, 0, 0.16f, h, 0.54f, accent);
                            g.Box(i * 0.22f, 0.08f, 0.29f, 0.14f, 0.06f, 0.06f, secondary);
                        }
                        break;
                    case AreaTerrainMotif.Rails:
                        for (int i = -2; i <= 2; i++)
                            g.Box(0, 0.085f, i * 0.13f, 0.58f, 0.07f, 0.055f, secondary);
                        g.Box(-0.22f, 0.16f, 0, 0.07f, 0.16f, 0.68f, accent);
                        g.Box(0.22f, 0.16f, 0, 0.07f, 0.16f, 0.68f, accent);
                        break;
                    case AreaTerrainMotif.Platters:
                        g.Disc(0.31f, 0.05f, 0.11f, secondary);
                        g.Disc(0.25f, 0.12f, 0.17f, accent);
                        g.Disc(0.08f, 0.17f, 0.23f, secondary);
                        g.Box(0.16f, 0.20f, 0, 0.24f, 0.04f, 0.055f, baseColor);
                        break;
                }
            }

            if (g.Vertices.Count > MaxVertices) throw new InvalidOperationException("Landmark mesh budget exceeded.");
            var mesh = new Mesh { name = "Hardware wall landmarks (runtime)" };
            mesh.SetVertices(g.Vertices);
            mesh.SetColors(g.Colors);
            mesh.SetTriangles(g.Indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private sealed class Geometry
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Indices = new List<int>();
            public Vector3 Origin;
            public Vector3 Scale;

            private void Vertex(Vector3 p, Color c)
            {
                Vertices.Add(Origin + Vector3.Scale(p, Scale));
                Colors.Add(c);
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
            {
                int k = Vertices.Count;
                Vertex(a,color); Vertex(b,color); Vertex(c,color); Vertex(d,color);
                Indices.Add(k); Indices.Add(k+1); Indices.Add(k+2);
                Indices.Add(k); Indices.Add(k+2); Indices.Add(k+3);
            }

            private void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int k = Vertices.Count;
                Vertex(a,color); Vertex(b,color); Vertex(c,color);
                Indices.Add(k); Indices.Add(k+1); Indices.Add(k+2);
            }

            private static Color Shade(Color c, float factor) => new Color(
                c.r * factor, c.g * factor, c.b * factor, 1f);

            public void Box(float x, float y, float z, float w, float h, float d, Color color)
            {
                float l = x-w/2, r = x+w/2, a = y-h/2, b = y+h/2, n = z-d/2, f = z+d/2;
                var p0 = new Vector3(l,a,n); var p1 = new Vector3(l,a,f);
                var p2 = new Vector3(r,a,f); var p3 = new Vector3(r,a,n);
                var p4 = new Vector3(l,b,n); var p5 = new Vector3(l,b,f);
                var p6 = new Vector3(r,b,f); var p7 = new Vector3(r,b,n);
                Quad(p4,p5,p6,p7,color);
                Quad(p3,p2,p1,p0,Shade(color,0.45f));
                Quad(p0,p1,p5,p4,Shade(color,0.68f));
                Quad(p1,p2,p6,p5,Shade(color,0.82f));
                Quad(p2,p3,p7,p6,Shade(color,0.68f));
                Quad(p3,p0,p4,p7,Shade(color,0.82f));
            }

            public void Disc(float radius, float bottom, float top, Color color)
            {
                const int segments = 16;
                for (int i = 0; i < segments; i++)
                {
                    float a = i * 2f * Mathf.PI / segments;
                    float b = (i+1) * 2f * Mathf.PI / segments;
                    var p = new Vector3(Mathf.Cos(a)*radius,bottom,Mathf.Sin(a)*radius);
                    var q = new Vector3(Mathf.Cos(b)*radius,bottom,Mathf.Sin(b)*radius);
                    var t = new Vector3(p.x,top,p.z);
                    var u = new Vector3(q.x,top,q.z);
                    Triangle(new Vector3(0,top,0),u,t,color);
                    Quad(p,t,u,q,Shade(color,0.72f));
                }
            }
        }
    }
}
