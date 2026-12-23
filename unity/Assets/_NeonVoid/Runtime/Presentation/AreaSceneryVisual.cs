using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// The lit outline of an area and the machinery it hangs over. Both come from the finished
    /// layout and a hash of the cell, never from a gameplay random stream, and neither has a
    /// collider: the walls the player touches are still the builder's boxes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AreaSceneryVisual : MonoBehaviour
    {
        public const int MaxMachines = 60;
        public const int MaxMovingMachines = 10;
        private const int MachineSpacingCells = 3;
        private const int MachineClearanceCells = 2;
        private const int OutsideMarginCells = 7;

        private Mesh _edges, _machines;
        public int MachineCount { get; private set; }
        public Mesh EdgeMesh => _edges;

        public void Configure(AreaLayout layout, Vector3 origin, float drawnWallHeight)
        {
            Material material = NeonModelMaterial.Shared;
            if (material == null || _edges != null) return;
            AreaTerrainTheme theme = AreaTerrainTheme.For(layout.Spec.Hardware);
            _edges = BuildEdges(layout, drawnWallHeight, theme);
            Host("Neon edges", _edges, material, origin, ShadowCastingMode.Off);
            BuildMachines(layout, origin, theme, material);
        }

        private GameObject Host(string label, Mesh mesh, Material material, Vector3 origin, ShadowCastingMode shadows)
        {
            var host = new GameObject(label);
            host.transform.SetParent(transform, false);
            host.transform.position = origin;
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            return host;
        }

        /// <summary>
        /// A light along the foot of every wall and a brighter one along its lip, merged into
        /// runs. This is what makes 'where can I walk' readable before anything else on screen.
        /// </summary>
        public static Mesh BuildEdges(AreaLayout layout, float height, in AreaTerrainTheme theme)
        {
            var mesh = new NeonMeshBuilder();
            AreaGrid grid = layout.Grid;
            float u = layout.CellSizeUnits;
            Color lip = theme.Neon * 0.82f;
            Color foot = Color.Lerp(theme.Neon, theme.Wall, 0.45f);
            for (int side = 0; side < 4; ++side)
            {
                bool horizontal = side < 2;
                int step = side % 2 == 0 ? 1 : -1;
                int rows = horizontal ? grid.Height : grid.Width;
                int length = horizontal ? grid.Width : grid.Height;
                for (int row = 0; row < rows; ++row)
                {
                    int from = -1;
                    for (int i = 0; i <= length; ++i)
                    {
                        bool edge = i < length && IsEdge(grid, horizontal, row, i, step);
                        if (edge && from < 0) from = i;
                        if (edge || from < 0) continue;
                        int to = i - 1;
                        Vector3 a = layout.WorldPositionOf(horizontal ? new AreaCell(from, row) : new AreaCell(row, from));
                        Vector3 b = layout.WorldPositionOf(horizontal ? new AreaCell(to, row) : new AreaCell(row, to));
                        Vector3 outward = horizontal ? new Vector3(0f, 0f, step) : new Vector3(step, 0f, 0f);
                        Vector3 middle = (a + b) * 0.5f + outward * (u * 0.5f);
                        float run = (to - from + 1) * u;
                        mesh.Block(middle - outward * 0.05f + Vector3.up * 0.03f, Size(horizontal, run, 0.05f, 0.05f), foot, 0.10f);
                        mesh.Block(middle + outward * 0.05f + Vector3.up * (height + 0.02f), Size(horizontal, run, 0.05f, 0.065f), lip, 0.32f);
                        from = -1;
                    }
                }
            }
            return mesh.ToMesh("Neon wall edges (runtime)");
        }

        private static Vector3 Size(bool horizontal, float run, float tall, float thick) =>
            horizontal ? new Vector3(run, tall, thick) : new Vector3(thick, tall, run);

        private static bool IsEdge(AreaGrid grid, bool horizontal, int row, int i, int step)
        {
            AreaCell cell = horizontal ? new AreaCell(i, row) : new AreaCell(row, i);
            if (!grid.IsWalkable(cell)) return false;
            return !grid.IsWalkable(horizontal ? new AreaCell(i, row + step) : new AreaCell(row + step, i));
        }

        private static float Hash(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(salt * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private void BuildMachines(AreaLayout layout, Vector3 origin, in AreaTerrainTheme theme, Material material)
        {
            var mesh = new NeonMeshBuilder();
            AreaGrid grid = layout.Grid;
            int moving = 0;
            for (int z = -OutsideMarginCells; z < grid.Height + OutsideMarginCells; z += MachineSpacingCells)
                for (int x = -OutsideMarginCells; x < grid.Width + OutsideMarginCells; x += MachineSpacingCells)
                {
                    if (MachineCount >= MaxMachines) break;
                    if (Hash(x, z, 1) > 0.62f || !Clear(grid, x, z)) continue;
                    // Below the floor, so nothing here can ever stand between the camera and a fight.
                    Vector3 at = layout.WorldPositionOf(new AreaCell(x, z)) + Vector3.up * -(2.6f + Hash(x, z, 2) * 3.4f);
                    float scale = 1.5f + Hash(x, z, 3) * 1.5f;
                    float turn = Mathf.Floor(Hash(x, z, 4) * 4f) * 90f;
                    MachineCount++;
                    bool turns = theme.Motif == AreaTerrainMotif.Raster || theme.Motif == AreaTerrainMotif.Platters;
                    if (turns && moving < MaxMovingMachines && Hash(x, z, 5) > 0.45f)
                    {
                        moving++;
                        Rotor(origin + at, scale, theme, layout.Spec.Hardware);
                    }
                    Machine(mesh, at, scale, turn, theme, Hash(x, z, 6));
                }
            if (mesh.VertexCount == 0) return;
            _machines = mesh.ToMesh("Machinery under the area (runtime)");
            Host("Machinery", _machines, material, origin, ShadowCastingMode.Off);
        }

        private static bool Clear(AreaGrid grid, int x, int z)
        {
            for (int dz = -MachineClearanceCells; dz <= MachineClearanceCells; ++dz)
                for (int dx = -MachineClearanceCells; dx <= MachineClearanceCells; ++dx)
                    if (grid.IsWalkable(new AreaCell(x + dx, z + dz))) return false;
            return true;
        }

        private static void Machine(NeonMeshBuilder mesh, Vector3 at, float scale, float turn, in AreaTerrainTheme theme, float hash)
        {
            Color body = theme.Wall * 0.40f, part = theme.Secondary * 0.30f, light = theme.Neon * 0.38f;
            mesh.At(at, new Vector3(0f, turn, 0f), scale);
            switch (theme.Motif)
            {
                case AreaTerrainMotif.HeatSink:
                    mesh.Block(new Vector3(0f, -0.35f, 0f), new Vector3(2f, 0.5f, 2f), body);
                    for (int i = -4; i <= 4; ++i)
                        mesh.Block(new Vector3(i * 0.22f, 0.35f, 0f), new Vector3(0.08f, 0.9f, 1.8f), i % 3 == 0 ? light : part, i % 3 == 0 ? 0.35f : 0f);
                    break;
                case AreaTerrainMotif.Raster:
                    mesh.Block(new Vector3(0f, -0.25f, 0f), new Vector3(2.1f, 0.4f, 2.1f), body)
                        .Band(18, 0.82f, 0.96f, -0.05f, 0.18f, part)
                        .Band(18, 0.90f, 0.95f, 0.18f, 0.21f, light, 0.6f, hash * 360f, 200f);
                    break;
                case AreaTerrainMotif.MemoryPages:
                    for (int i = -2; i <= 2; ++i)
                    {
                        mesh.Block(new Vector3(i * 0.42f, 0.2f, 0f), new Vector3(0.12f, 1.1f, 2.0f), body);
                        for (int k = -1; k <= 1; ++k)
                            mesh.Block(new Vector3(i * 0.42f, 0.25f, k * 0.6f), new Vector3(0.24f, 0.6f, 0.40f), part);
                        mesh.Block(new Vector3(i * 0.42f, 0.77f, 0f), new Vector3(0.14f, 0.05f, 2.0f), light, 0.5f);
                    }
                    break;
                case AreaTerrainMotif.Rails:
                    mesh.Block(new Vector3(0f, -0.2f, 0f), new Vector3(1.1f, 0.3f, 3.4f), body);
                    for (int s = -1; s <= 1; s += 2)
                        mesh.Block(new Vector3(s * 0.32f, 0.02f, 0f), new Vector3(0.08f, 0.14f, 3.4f), light, 0.55f);
                    mesh.Block(new Vector3(0f, 0.15f, Mathf.Lerp(-1.2f, 1.2f, hash)), new Vector3(0.9f, 0.4f, 0.8f), part, 0f, 0.8f);
                    break;
                default:
                    mesh.Block(new Vector3(0f, -0.35f, 0f), new Vector3(2.2f, 0.4f, 2.6f), body)
                        .Prism(24, 0.98f, 0.98f, -0.10f, 0f, part)
                        .Band(24, 0.52f, 0.56f, 0.005f, 0.025f, light, 0.6f, hash * 360f, 230f)
                        .At(at + new Vector3(0f, 0.12f * scale, 0f), new Vector3(0f, turn + 30f, 0f), scale)
                        .Block(new Vector3(0.95f, 0f, 0.2f), new Vector3(0.12f, 0.07f, 1.5f), part, 0f, 0.7f);
                    break;
            }
        }

        private void Rotor(Vector3 at, float scale, in AreaTerrainTheme theme, HardwareId hardware)
        {
            Color part = theme.Secondary * 0.36f, light = theme.Neon * 0.42f;
            bool fan = theme.Motif == AreaTerrainMotif.Raster;
            ModelSpec spec = ModelSpec.Cached($"rotor/{hardware}", () =>
            {
                var mesh = new NeonMeshBuilder();
                if (fan)
                {
                    mesh.Prism(10, 0.20f, 0.16f, 0f, 0.20f, light, 0.6f);
                    for (int i = 0; i < 7; ++i)
                        mesh.At(Vector3.zero, new Vector3(0f, i * 51.43f, 10f)).Block(new Vector3(0.06f, 0.10f, 0.50f), new Vector3(0.26f, 0.04f, 0.58f), part);
                }
                else
                    mesh.Prism(24, 0.94f, 0.94f, 0.04f, 0.10f, part)
                        .Band(24, 0.70f, 0.75f, 0.101f, 0.12f, light, 0.7f, 0f, 140f)
                        .Prism(10, 0.16f, 0.12f, 0.10f, 0.20f, light, 0.7f);
                return new ModelSpec { HoverUnits = 0f, LeanDegrees = 0f }
                    .Add(mesh, "Rotor", default, ModelMotion.Spin, Vector3.up, fan ? 210f : 75f);
            });
            var host = new GameObject("Rotor");
            host.transform.SetParent(transform, false);
            host.transform.position = at;
            NeonModelAnimator.Attach(host, spec, scale);
        }

        private void OnDestroy()
        {
            if (_edges != null) Destroy(_edges);
            if (_machines != null) Destroy(_machines);
        }
    }
}
