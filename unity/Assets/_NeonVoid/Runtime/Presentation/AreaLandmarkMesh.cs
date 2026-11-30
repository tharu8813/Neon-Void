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

        /// <summary>Low inlays and equipment inside rooms, entirely outside the physics mesh.</summary>
        public static Mesh BuildRoomDetails(AreaLayout layout)
        {
            var geometry = new Geometry { Scale = Vector3.one };
            AreaTerrainTheme theme = AreaTerrainTheme.For(layout.Spec.Hardware);
            Color trim = Color.Lerp(theme.Accent, theme.Secondary, 0.25f);
            float unit = layout.CellSizeUnits;

            foreach (AreaRoom room in layout.Rooms)
            {
                float x = room.Width * unit * 0.5f - 0.45f;
                float z = room.Height * unit * 0.5f - 0.45f;
                geometry.Origin = new Vector3((room.MinX + room.Width * 0.5f) * unit, 0f,
                    (room.MinY + room.Height * 0.5f) * unit);

                // Bracket corners frame the rooms without painting an artificial boundary
                // across their doorways.
                for (int sideX = -1; sideX <= 1; sideX += 2)
                    for (int sideZ = -1; sideZ <= 1; sideZ += 2)
                    {
                        geometry.Box(sideX * (x - 0.55f), 0.025f, sideZ * z, 1.20f, 0.03f, 0.12f, trim);
                        geometry.Box(sideX * x, 0.025f, sideZ * (z - 0.55f), 0.12f, 0.03f, 1.20f, trim);
                    }

                Color plate = Color.Lerp(theme.Floor, theme.Secondary, 0.28f);
                switch (theme.Motif)
                {
                    case AreaTerrainMotif.HeatSink:
                        for (int strip = -2; strip <= 2; strip++)
                            geometry.Box(strip * 0.46f, 0.016f, 0f, 0.24f, 0.025f, z * 1.35f,
                                strip == 0 ? trim : plate);
                        break;
                    case AreaTerrainMotif.Raster:
                        for (int row = -1; row <= 1; row++)
                            for (int column = -2; column <= 2; column++)
                                geometry.Box(column * x * 0.29f, 0.016f, row * z * 0.48f,
                                    x * 0.22f, 0.022f, 0.35f, (row + column) % 2 == 0 ? trim : plate);
                        break;
                    case AreaTerrainMotif.MemoryPages:
                        for (int bank = -1; bank <= 1; bank++)
                        {
                            float xpos = bank * x * 0.44f;
                            geometry.Box(xpos, 0.018f, 0f, x * 0.32f, 0.025f, z * 1.25f, plate);
                            for (int contact = -2; contact <= 2; contact++)
                                geometry.Box(xpos, 0.033f, contact * z * 0.23f,
                                    x * 0.25f, 0.015f, 0.10f, trim);
                        }
                        break;
                    case AreaTerrainMotif.Rails:
                        bool alongX = room.Width > room.Height;
                        for (int side = -1; side <= 1; side += 2)
                            geometry.Box(alongX ? 0f : side * 0.84f, 0.020f,
                                alongX ? side * 0.84f : 0f, alongX ? x * 1.65f : 0.12f,
                                0.024f, alongX ? 0.12f : z * 1.65f, trim);
                        break;
                    case AreaTerrainMotif.Platters:
                        geometry.Disc(2.03f, 0.008f, 0.030f, plate);
                        geometry.Disc(1.75f, 0.030f, 0.042f, trim);
                        geometry.Disc(1.57f, 0.042f, 0.048f, plate);
                        geometry.Disc(0.48f, 0.048f, 0.063f, trim);
                        break;
                }
            }

            DrawStation(layout.Start, trim, 1.2f);
            foreach (AreaCell cell in layout.Objectives)
                DrawStation(cell, new Color(0.90f, 0.63f, 0.25f), 1.05f);
            DrawStation(layout.Boss, new Color(0.76f, 0.26f, 0.36f), 1.5f);
            DrawStation(layout.Purification, new Color(0.31f, 0.76f, 0.82f), 0.85f);
            DrawStation(layout.Extraction, new Color(0.38f, 0.83f, 0.58f), 0.85f);

            var mesh = new Mesh { name = "Hardware room and station inlays (runtime)" };
            mesh.SetVertices(geometry.Vertices);
            mesh.SetColors(geometry.Colors);
            mesh.SetTriangles(geometry.Indices, 0);
            mesh.RecalculateBounds();
            return mesh;

            void DrawStation(AreaCell cell, Color color, float radius)
            {
                geometry.Origin = layout.WorldPositionOf(cell);
                geometry.Disc(radius, 0.061f, 0.080f, color);
                geometry.Disc(radius * 0.83f, 0.080f, 0.097f, theme.Floor);
            }
        }

        // Each edge costs at most 16 vertices. Cap decorative work independently of grid
        // size; this must never change a generated layout or consume its random stream.
        public const int MaxCorridorEdges = 512;
        public const int MaxCorridorVertices = MaxCorridorEdges * 16;

        /// <summary>Surface-only circuit traces along real corridor edges and room entrances.
        /// No hazard/station cells, colliders, navigation changes or fabricated connections.</summary>
        public static Mesh BuildCorridorDetails(AreaLayout layout)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            var g = new Geometry { Scale = Vector3.one };
            var grid = layout.Grid;
            var theme = AreaTerrainTheme.For(layout.Spec.Hardware);
            float u = layout.CellSizeUnits;
            var reserved = new HashSet<AreaCell>(layout.Hazards)
                { layout.Start, layout.Boss, layout.Purification, layout.Extraction };
            foreach (var objective in layout.Objectives) reserved.Add(objective);
            var roomCells = new HashSet<AreaCell>();
            foreach (var room in layout.Rooms)
                for (int z = room.MinY; z <= room.MaxY; z++)
                    for (int x = room.MinX; x <= room.MaxX; x++)
                        roomCells.Add(new AreaCell(x, z));

            var edges = new List<(AreaCell from, AreaCell to, bool doorway)>();
            for (int z = 0; z < grid.Height; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    var from = new AreaCell(x, z);
                    if (!grid.IsWalkable(from) || reserved.Contains(from)) continue;
                    AddEdge(from, new AreaCell(x + 1, z));
                    AddEdge(from, new AreaCell(x, z + 1));
                }

            // Prioritize entrances, then sample the remaining edges evenly when capped.
            var doors = new List<(AreaCell from, AreaCell to, bool doorway)>();
            var routes = new List<(AreaCell from, AreaCell to, bool doorway)>();
            foreach (var edge in edges)
                if (edge.doorway) doors.Add(edge); else routes.Add(edge);
            DrawSample(doors, Mathf.Min(doors.Count, MaxCorridorEdges));
            DrawSample(routes, Mathf.Min(routes.Count, Mathf.Max(0, MaxCorridorEdges - doors.Count)));

            var mesh = new Mesh { name = "Hardware corridor circuits (runtime)" };
            mesh.SetVertices(g.Vertices);
            mesh.SetColors(g.Colors);
            mesh.SetTriangles(g.Indices, 0);
            mesh.RecalculateBounds();
            return mesh;

            void AddEdge(AreaCell from, AreaCell to)
            {
                if (!grid.IsWalkable(to) || reserved.Contains(to)) return;
                bool a = roomCells.Contains(from), b = roomCells.Contains(to);
                if (a && b) return;
                edges.Add((from, to, a != b));
            }

            void DrawSample(List<(AreaCell from, AreaCell to, bool doorway)> list, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    var edge = list[(int)((long)i * list.Count / count)];
                    Vector3 a = layout.WorldPositionOf(edge.from) + Vector3.up * 0.012f;
                    Vector3 b = layout.WorldPositionOf(edge.to) + Vector3.up * 0.012f;
                    Vector3 dir = (b - a).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, dir);
                    Vector3 mid = (a + b) * 0.5f;
                    Color trace = Color.Lerp(theme.Floor, theme.Accent, 0.55f);
                    Color detail = Color.Lerp(theme.Floor, theme.Secondary, 0.65f);
                    float margin = u * 0.13f;
                    if (edge.doorway)
                    {
                        // A threshold on a real room-to-corridor boundary, not a barrier.
                        g.Trace(mid - side * u * 0.34f, mid + side * u * 0.34f, detail, u * 0.035f);
                        Vector3 strip = dir * u * 0.10f;
                        g.Trace(mid + strip - side * u * 0.24f, mid + strip + side * u * 0.24f,
                            trace, u * 0.02f);
                        continue;
                    }
                    switch (theme.Motif)
                    {
                        case AreaTerrainMotif.HeatSink:
                            g.Trace(a, b, trace, u * 0.028f);
                            for (int k = -1; k <= 1; k++)
                            {
                                Vector3 center = mid + dir * k * u * 0.24f;
                                g.Trace(center - side * u * 0.20f, center + side * u * 0.20f, detail, u * 0.016f);
                            }
                            break;
                        case AreaTerrainMotif.Raster:
                            g.Trace(a + side * margin, mid + side * margin, trace, u * 0.035f);
                            g.Trace(mid - side * margin, b - side * margin, detail, u * 0.035f);
                            g.Trace(mid - side * margin, mid + side * margin, trace, u * 0.018f);
                            break;
                        case AreaTerrainMotif.MemoryPages:
                            for (int k = -1; k <= 1; k++)
                            {
                                Vector3 center = mid + dir * k * u * 0.26f;
                                g.Trace(center - side * u * 0.26f, center + side * u * 0.26f, detail, u * 0.04f);
                            }
                            break;
                        case AreaTerrainMotif.Rails:
                            g.Trace(a - side * margin, b - side * margin, trace, u * 0.028f);
                            g.Trace(a + side * margin, b + side * margin, trace, u * 0.028f);
                            g.Trace(mid - side * u * 0.22f, mid + side * u * 0.22f, detail, u * 0.022f);
                            break;
                        case AreaTerrainMotif.Platters:
                            g.Trace(a, mid - dir * u * 0.16f, trace, u * 0.03f);
                            g.Trace(mid + dir * u * 0.16f, b, trace, u * 0.03f);
                            g.Trace(mid - side * u * 0.24f, mid + side * u * 0.24f, detail, u * 0.045f);
                            break;
                    }
                }
            }
        }

        public static Mesh BuildDeck(bool motherboard, float radius, float halfSpan)
        {
            var geometry = new Geometry { Scale = Vector3.one };
            Color baseColor = motherboard ? new Color(0.085f, 0.19f, 0.19f) : new Color(0.09f, 0.15f, 0.23f);
            Color trim = motherboard ? new Color(0.12f, 0.44f, 0.38f) : new Color(0.21f, 0.45f, 0.57f);
            float edge = halfSpan - 0.45f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                geometry.Box(0f, 0.08f, sign * edge, edge * 2f, 0.15f, 0.36f, baseColor);
                geometry.Box(sign * edge, 0.08f, 0f, 0.36f, 0.15f, edge * 2f, baseColor);
                for (int side = -1; side <= 1; side += 2)
                {
                    geometry.Box(sign * (edge - 0.8f), 0.23f, side * (edge - 0.8f),
                        1.36f, 0.46f, 1.36f, baseColor);
                    geometry.Box(sign * (edge - 0.8f), 0.49f, side * (edge - 0.8f),
                        0.92f, 0.08f, 0.92f, trim);
                }
            }

            geometry.Disc(radius * 0.31f, 0.006f, 0.029f, trim);
            geometry.Disc(radius * 0.28f, 0.030f, 0.046f, baseColor);
            if (motherboard)
            {
                geometry.Box(0f, 0.053f, 0f, 2.42f, 0.10f, 2.42f, trim);
                geometry.Box(0f, 0.14f, 0f, 2.12f, 0.10f, 2.12f, baseColor);
            }

            int count = motherboard ? HardwareIds.All.Length : HubTerminals.All.Length;
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 forward = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 right = new Vector3(forward.z, 0f, -forward.x);
                Color signal = motherboard
                    ? Color.Lerp(AreaTerrainTheme.For(HardwareIds.All[i]).Accent, trim, 0.25f) : trim;
                geometry.Origin = forward * radius;
                geometry.Disc(motherboard ? 1.8f : 1.42f, 0.009f, 0.033f, signal);
                geometry.Disc(motherboard ? 1.55f : 1.2f, 0.034f, 0.051f, baseColor);
                geometry.Origin = Vector3.zero;

                float start = radius * 0.34f;
                float end = radius - (motherboard ? 1.85f : 1.50f);
                for (int rail = -1; rail <= 1; rail += 2)
                {
                    Vector3 offset = right * (rail * 0.38f) + Vector3.up * 0.025f;
                    geometry.Trace(offset + forward * start, offset + forward * end, signal);
                }
            }

            var mesh = new Mesh { name = motherboard ? "Motherboard traces (runtime)" : "Hub deck inlays (runtime)" };
            mesh.SetVertices(geometry.Vertices);
            mesh.SetColors(geometry.Colors);
            mesh.SetTriangles(geometry.Indices, 0);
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

            public void Trace(Vector3 start, Vector3 end, Color color, float halfWidth = 0.055f)
            {
                Vector3 cross = Vector3.Cross(Vector3.up, (end - start).normalized) * halfWidth;
                Quad(start - cross, end - cross, end + cross, start + cross, color);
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
