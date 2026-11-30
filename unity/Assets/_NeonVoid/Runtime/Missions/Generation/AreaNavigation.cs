using System.Collections.Generic;
using UnityEngine;

namespace NeonVoid.Missions.Generation
{
    /// <summary>Bounded shared distance fields for enemies pursuing the same goal cells.</summary>
    public sealed class AreaNavigation
    {
        private static readonly AreaCell[] Neighbors =
        {
            new AreaCell(1, 0), new AreaCell(-1, 0), new AreaCell(0, 1), new AreaCell(0, -1),
        };

        private readonly AreaLayout _layout;
        private readonly Vector3 _origin;
        public const int RetainedGoalCount = 4;
        private sealed class CachedField
        {
            public AreaCell Goal;
            public int[] Distances;
            public int WalkableCount = -1;
            public long LastUsed;
        }

        private readonly CachedField[] _fields = new CachedField[RetainedGoalCount];
        private readonly Queue<AreaCell> _frontier = new Queue<AreaCell>();
        private long _accessSequence;

        /// <summary>Diagnostic counter: actual BFS builds, not individual approach requests.</summary>
        public long DistanceFieldBuildCount { get; private set; }

        public AreaNavigation(AreaLayout layout, Vector3 origin)
        {
            _layout = layout;
            _origin = origin;
        }

        public AreaCell CellAt(Vector3 position)
        {
            Vector3 local = (position - _origin) / _layout.CellSizeUnits;
            return new AreaCell(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.z));
        }

        public bool IsWalkable(Vector3 position) => _layout.Grid.IsWalkable(CellAt(position));

        /// <summary>Checks the whole planar body against blocked cells, not just its centre.</summary>
        public bool CanOccupy(Vector3 position, float radius)
        {
            if (!IsWalkable(position)) return false;
            float size = _layout.CellSizeUnits;
            Vector3 local = position - _origin;
            radius = Mathf.Max(0f, radius);
            int minX = Mathf.FloorToInt((local.x - radius) / size);
            int maxX = Mathf.FloorToInt((local.x + radius) / size);
            int minZ = Mathf.FloorToInt((local.z - radius) / size);
            int maxZ = Mathf.FloorToInt((local.z + radius) / size);
            for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
            {
                if (_layout.Grid.IsWalkable(new AreaCell(x, z))) continue;
                float nearestX = Mathf.Clamp(local.x, x * size, (x + 1) * size);
                float nearestZ = Mathf.Clamp(local.z, z * size, (z + 1) * size);
                float dx = local.x - nearestX, dz = local.z - nearestZ;
                if (dx * dx + dz * dz < radius * radius) return false;
            }
            return true;
        }

        /// <summary>Substeps long displacements so a dash cannot jump over a blocked cell.</summary>
        public bool CanTraverse(Vector3 from, Vector3 movement, float radius)
        {
            float distance = new Vector2(movement.x, movement.z).magnitude;
            float spacing = Mathf.Max(0.05f, Mathf.Min(_layout.CellSizeUnits * 0.25f, radius * 0.5f));
            int steps = Mathf.Max(1, Mathf.CeilToInt(distance / spacing));
            for (int i = 1; i <= steps; i++)
                if (!CanOccupy(from + movement * (i / (float)steps), radius)) return false;
            return true;
        }

        public Vector2 Approach(Vector3 from, Vector3 to, float bodyRadius)
        {
            AreaCell start = CellAt(from);
            AreaCell goal = CellAt(to);
            if (!_layout.Grid.IsWalkable(start) || !_layout.Grid.IsWalkable(goal))
                return Vector2.zero;

            // Same-cell steering needs no graph traversal.
            if (start.Equals(goal))
                return new Vector2(to.x - from.x, to.z - from.z);

            int[] distances = FieldFor(goal);
            int steps = _layout.Grid.DistanceAt(distances, start);
            if (steps < 0) return Vector2.zero;
            if (steps == 0)
                return new Vector2(to.x - from.x, to.z - from.z);

            Vector3 center = _origin + _layout.WorldPositionOf(start);
            center.y = from.y;
            foreach (AreaCell offset in Neighbors)
            {
                var next = new AreaCell(start.X + offset.X, start.Y + offset.Y);
                if (_layout.Grid.DistanceAt(distances, next) != steps - 1) continue;

                Vector3 waypoint = _origin + _layout.WorldPositionOf(next);
                waypoint.y = from.y;
                float safeOffset = Mathf.Max(0.08f, _layout.CellSizeUnits * 0.5f - bodyRadius - 0.12f);
                if (offset.X != 0 && Mathf.Abs(center.z - from.z) > safeOffset)
                    return new Vector2(0f, center.z - from.z);
                if (offset.Y != 0 && Mathf.Abs(center.x - from.x) > safeOffset)
                    return new Vector2(center.x - from.x, 0f);

                Vector3 delta = waypoint - from;
                return new Vector2(delta.x, delta.z);
            }
            return Vector2.zero;
        }

        private int[] FieldFor(AreaCell goal)
        {
            int walkableCount = _layout.Grid.WalkableCount;
            long access = ++_accessSequence;
            int replacement = 0;
            for (int i = 0; i < _fields.Length; i++)
            {
                CachedField entry = _fields[i];
                if (entry != null && entry.WalkableCount == walkableCount && entry.Goal.Equals(goal))
                {
                    entry.LastUsed = access;
                    return entry.Distances;
                }

                // AreaGrid only supports carving. Every actual topology change increases
                // WalkableCount; carving an already open cell correctly keeps it unchanged.
                CachedField chosen = _fields[replacement];
                if (chosen == null || chosen.WalkableCount != walkableCount) continue;
                if (entry == null || entry.WalkableCount != walkableCount ||
                    entry.LastUsed < chosen.LastUsed)
                    replacement = i;
            }

            CachedField field = _fields[replacement];
            if (field == null)
            {
                field = new CachedField { Distances = new int[_layout.Grid.Width * _layout.Grid.Height] };
                _fields[replacement] = field;
            }

            _layout.Grid.FillDistanceField(goal, field.Distances, _frontier);
            field.Goal = goal;
            field.WalkableCount = walkableCount;
            field.LastUsed = access;
            DistanceFieldBuildCount++;
            return field.Distances;
        }
    }
}
