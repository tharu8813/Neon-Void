using UnityEngine;

namespace NeonVoid.Missions.Generation
{
    /// <summary>One shared distance field for enemies pursuing the same player cell.</summary>
    public sealed class AreaNavigation
    {
        private static readonly AreaCell[] Neighbors =
        {
            new AreaCell(1, 0), new AreaCell(-1, 0), new AreaCell(0, 1), new AreaCell(0, -1),
        };

        private readonly AreaLayout _layout;
        private readonly Vector3 _origin;
        private AreaCell _destination;
        private int[] _distances;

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

        public Vector2 Approach(Vector3 from, Vector3 to, float bodyRadius)
        {
            AreaCell start = CellAt(from);
            AreaCell goal = CellAt(to);
            if (!_layout.Grid.IsWalkable(start) || !_layout.Grid.IsWalkable(goal))
                return Vector2.zero;

            if (_distances == null || !_destination.Equals(goal))
            {
                _destination = goal;
                _distances = _layout.Grid.DistanceField(goal);
            }

            int steps = _layout.Grid.DistanceAt(_distances, start);
            if (steps <= 0) return Vector2.zero;

            Vector3 center = _origin + _layout.WorldPositionOf(start);
            center.y = from.y;
            foreach (AreaCell offset in Neighbors)
            {
                var next = new AreaCell(start.X + offset.X, start.Y + offset.Y);
                if (_layout.Grid.DistanceAt(_distances, next) != steps - 1) continue;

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
    }
}
