using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    internal sealed class AreaMinimap : VisualElement
    {
        private readonly Label _heading;
        private readonly VisualElement _map;
        private readonly VisualElement _player;
        private AreaBuildResult _area;
        private Label[] _markers;
        private bool[] _visited;
        private int _objectivesComplete;
        private bool _bossDefeated;

        public AreaMinimap()
        {
            name = "areaMinimap";
            pickingMode = PickingMode.Ignore;
            AddToClassList("area-minimap");
            _heading = new Label { pickingMode = PickingMode.Ignore };
            _heading.AddToClassList("area-minimap__heading");
            Add(_heading);
            _map = new VisualElement { pickingMode = PickingMode.Ignore };
            _map.AddToClassList("area-minimap__map");
            _map.generateVisualContent += DrawGeometry;
            _map.RegisterCallback<GeometryChangedEvent>(_ => PositionMarkers());
            Add(_map);
            var legend = new Label("? 미탐색   ! 목표   ▲ 위험   B 보스") { pickingMode = PickingMode.Ignore };
            legend.AddToClassList("area-minimap__legend");
            Add(legend);
            _player = new VisualElement { pickingMode = PickingMode.Ignore };
            _player.AddToClassList("area-minimap__player");
        }

        public void Render(AreaBuildResult area, Transform player, bool covered)
        {
            if (_area != area)
                Bind(area);

            bool visible = area != null && player != null && !covered;
            style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            int complete = area.Runtime.Flow?.ObjectivesCompletedInArea ?? 0;
            bool defeated = area.BossGate.IsDefeated;
            if (_objectivesComplete != complete || _bossDefeated != defeated)
            {
                _objectivesComplete = complete;
                _bossDefeated = defeated;
                for (int i = 0; i < _markers.Length; ++i) DisplayRoom(i);
            }

            Vector3 local = (player.position - area.Origin) / area.Layout.CellSizeUnits;
            var cell = new AreaCell(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.z));
            for (int i = 0; i < _visited.Length; ++i)
            {
                if (_visited[i] || !area.Layout.Rooms[i].Contains(cell)) continue;
                _visited[i] = true;
                DisplayRoom(i);
                _map.MarkDirtyRepaint();
                break;
            }

            Vector2 point = Point(local.x, local.z);
            _player.style.left = point.x - 4f;
            _player.style.top = point.y - 4f;
        }

        private void Bind(AreaBuildResult area)
        {
            _area = area;
            _map.Clear();
            if (area == null) return;
            _heading.text = area.Layout.Spec.Hardware.ToString().ToUpperInvariant() + "   /   구역 지도";
            _visited = new bool[area.Layout.Rooms.Count];
            _markers = new Label[_visited.Length];
            for (int i = 0; i < _markers.Length; ++i)
            {
                _markers[i] = new Label { pickingMode = PickingMode.Ignore };
                _markers[i].AddToClassList("area-minimap__marker");
                _map.Add(_markers[i]);
                DisplayRoom(i);
            }
            _map.Add(_player);
            PositionMarkers();
            _map.MarkDirtyRepaint();
        }

        private void DisplayRoom(int index)
        {
            AreaLayout layout = _area.Layout;
            AreaRoom room = layout.Rooms[index];
            string glyph = _visited[index] ? "" : "?";
            if (room.Contains(layout.Start)) glyph = "↳";
            foreach (AreaCell hazard in layout.Hazards)
                if (room.Contains(hazard)) glyph = "▲";
            for (int i = 0; i < layout.Objectives.Count; ++i)
            {
                if (!room.Contains(layout.Objectives[i])) continue;
                AreaObjectiveDevice device = _area.Devices[i];
                glyph = device != null && device.IsCompleted ? "✓" : "!";
            }
            if (room.Contains(layout.Boss))
                glyph = _area.BossGate.IsDefeated ? "✓" : "B";

            _markers[index].text = glyph;
            _markers[index].EnableInClassList("area-minimap__marker--special", glyph is "!" or "▲" or "B");
        }

        private void PositionMarkers()
        {
            if (_area == null) return;
            for (int i = 0; i < _markers.Length; ++i)
            {
                AreaRoom room = _area.Layout.Rooms[i];
                Vector2 point = Point(room.MinX + room.Width * 0.5f, room.MinY + room.Height * 0.5f);
                _markers[i].style.left = point.x - 9f;
                _markers[i].style.top = point.y - 8f;
                DisplayRoom(i);
            }
        }


        private float CellPixels => Mathf.Max(0f, Mathf.Min(
            (_map.contentRect.width - 8f) / _area.Layout.Grid.Width,
            (_map.contentRect.height - 8f) / _area.Layout.Grid.Height));

        private Vector2 Point(float x, float z)
        {
            AreaGrid grid = _area.Layout.Grid;
            float scale = CellPixels;
            return new Vector2(
                (_map.contentRect.width - scale * grid.Width) * 0.5f + x * scale,
                (_map.contentRect.height - scale * grid.Height) * 0.5f + (grid.Height - z) * scale);
        }

        private void DrawGeometry(MeshGenerationContext context)
        {
            if (_area == null || CellPixels <= 0f) return;
            AreaLayout layout = _area.Layout;
            float size = CellPixels;
            Painter2D painter = context.painter2D;
            painter.fillColor = new Color(0.13f, 0.21f, 0.29f);
            painter.BeginPath();
            for (int z = 0; z < layout.Grid.Height; ++z)
            {
                int x = 0;
                while (x < layout.Grid.Width)
                {
                    int start = x++;
                    if (!layout.Grid.IsWalkable(new AreaCell(start, z))) continue;
                    while (x < layout.Grid.Width && layout.Grid.IsWalkable(new AreaCell(x, z))) x++;
                    Rectangle(painter, Point(start, z + 1f), (x - start) * size, size);
                }
            }
            painter.Fill();

            for (int i = 0; i < layout.Rooms.Count; ++i)
            {
                AreaRoom room = layout.Rooms[i];
                Vector2 top = Point(room.MinX, room.MaxY + 1);
                painter.fillColor = _visited[i] ? new Color(0.15f, 0.36f, 0.43f) : new Color(0.12f, 0.18f, 0.25f);
                painter.strokeColor = _visited[i] ? new Color(0.31f, 0.74f, 0.77f) : new Color(0.29f, 0.39f, 0.51f);
                painter.lineWidth = 1f;
                painter.BeginPath();
                Rectangle(painter, top, room.Width * size, room.Height * size);
                painter.Fill();
                painter.Stroke();
            }
        }

        private static void Rectangle(Painter2D painter, Vector2 top, float width, float height)
        {
            painter.MoveTo(top);
            painter.LineTo(top + new Vector2(width, 0f));
            painter.LineTo(top + new Vector2(width, height));
            painter.LineTo(top + new Vector2(0f, height));
            painter.ClosePath();
        }
    }
}
