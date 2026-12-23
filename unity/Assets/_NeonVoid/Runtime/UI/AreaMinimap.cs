using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    public sealed class AreaMinimap : VisualElement
    {
        private readonly Label _heading;
        private readonly VisualElement _map;
        private readonly VisualElement _player;
        private readonly Label _progress;
        private readonly Label _next;
        private readonly Label _destination;
        private AreaRoomGate[] _gates;
        private int[] _alive;
        private int _currentRoom = -1;
        private AreaBuildResult _area;
        private Label[] _markers;
        private bool[] _visited;
        private AreaProgressPhase _phase;
        private bool _canExtract;
        private bool _bossOpen;
        private RoomMarkerState[] _roomStates;
        private int _lastExplored = -1, _lastComplete = -1;
        private Vector2 _lastPlayerPoint = new Vector2(float.NaN, float.NaN);

        private struct RoomMarkerState
        {
            public bool Hazard, Boss, Start, Supply, Challenge, Event, Initialized, Visited, Current;
            public int Objective, Alive;
            public string Special;
        }

        public int MarkerRefreshCount { get; private set; }

        public AreaMinimap()
        {
            name = "areaMinimap";
            pickingMode = PickingMode.Ignore;
            AddToClassList("area-minimap");
            _heading = new Label { pickingMode = PickingMode.Ignore };
            _heading.AddToClassList("area-minimap__heading");
            Add(_heading);
            _progress = new Label { name = "mapProgress", pickingMode = PickingMode.Ignore };
            _progress.AddToClassList("area-minimap__progress");
            Add(_progress);
            _map = new VisualElement { pickingMode = PickingMode.Ignore };
            _map.AddToClassList("area-minimap__map");
            _map.generateVisualContent += DrawGeometry;
            _map.RegisterCallback<GeometryChangedEvent>(_ => PositionMarkers());
            Add(_map);
            _next = new Label { name = "mapNext", pickingMode = PickingMode.Ignore };
            _next.AddToClassList("area-minimap__progress");
            Add(_next);
            var legend = new Label("? 미탐색   ! 목표   ▲ 위험   B 보스\n◇ 보급   ★ 정예 도전   ◆ 이벤트\n숫자 남은 적   ✓ 완료   P 정화   E 철수") { pickingMode = PickingMode.Ignore };
            legend.AddToClassList("area-minimap__legend");
            Add(legend);
            _destination = new Label { name = "mapDestination", pickingMode = PickingMode.Ignore };
            _destination.AddToClassList("area-minimap__destination");
            _player = new VisualElement { name = "mapPlayer", pickingMode = PickingMode.Ignore };
            _player.AddToClassList("area-minimap__player");
        }

        public void Render(AreaBuildResult area, Transform player, bool covered)
        {
            if (area != null && area.Root == null) area = null;
            if (_area != area)
                Bind(area);

            bool available = area != null && area.Root != null && player != null;
            SetDisplay(this, available && !covered);
            if (!available) return;

            var flow = area.Runtime.Flow;
            var phase = flow?.AreaPhase ?? AreaProgressPhase.None;
            bool canExtract = flow != null && flow.CanExtract;
            bool bossOpen = area.BossGate.IsOpen;
            bool dirty = _phase != phase || _canExtract != canExtract || _bossOpen != bossOpen;
            _phase = phase;
            _canExtract = canExtract;
            _bossOpen = bossOpen;

            Vector3 local = (player.position - area.Origin) / area.Layout.CellSizeUnits;
            var cell = new AreaCell(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.z));
            bool inside = area.Layout.Grid.IsWalkable(cell);
            int roomIndex = -1, explored = 0;
            for (int i = 0; i < _visited.Length; ++i)
            {
                if (inside && area.Layout.Rooms[i].Contains(cell))
                {
                    roomIndex = i;
                    if (!_visited[i])
                    {
                        _visited[i] = true;
                        dirty = true;
                    }
                }
                if (_visited[i]) explored++;
                int remaining = _gates[i] != null ? _gates[i].AliveCount : -1;
                if (_alive[i] != remaining)
                {
                    _alive[i] = remaining;
                    dirty = true;
                }
            }

            if (_currentRoom != roomIndex)
            {
                _currentRoom = roomIndex;
                dirty = true;
            }
            // Objective markers can change even when the area's aggregate count doesn't,
            // e.g. a sequence node lights or resets. Refresh the small marker set directly.
            for (int i = 0; i < _markers.Length; ++i)
                DisplayRoom(i);

            int complete = flow?.ObjectivesCompletedInArea ?? 0;
            if (_lastExplored != explored || _lastComplete != complete)
            {
                _lastExplored = explored;
                _lastComplete = complete;
                SetText(_progress, $"탐험 {explored}/{_visited.Length}   ·   목표 {complete}/{area.Devices.Length}");
            }
            SetText(_next, phase switch
            {
                AreaProgressPhase.Objectives => "다음: 목표 완료",
                AreaProgressPhase.Boss => "다음: 보스 처치",
                AreaProgressPhase.Purification => "다음: 정화 콘솔",
                AreaProgressPhase.Purified => area.Runtime.IsExtractionArmed ? "철수 확인 가능" : "정화 완료 · 철수 또는 귀환",
                _ => "구역 탐험",
            });
            PositionDestination();
            SetDisplay(_player, inside);
            Vector2 point = Point(local.x, local.z);
            if (_lastPlayerPoint.x != point.x) _player.style.left = point.x - 4f;
            if (_lastPlayerPoint.y != point.y) _player.style.top = point.y - 4f;
            _lastPlayerPoint = point;
            if (dirty) _map.MarkDirtyRepaint();
        }

        private static void SetDisplay(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display.value != display) element.style.display = display;
        }

        private static void SetText(Label label, string value)
        {
            if (label.text != value) label.text = value;
        }

        private void Bind(AreaBuildResult area)
        {
            _area = area;
            _map.Clear();
            _currentRoom = -1;
            _phase = AreaProgressPhase.None;
            _canExtract = false;
            _bossOpen = false;
            _lastExplored = _lastComplete = -1;
            _lastPlayerPoint = new Vector2(float.NaN, float.NaN);
            MarkerRefreshCount = 0;
            if (area == null)
            {
                _gates = null;
                _alive = null;
                _markers = null;
                _visited = null;
                _roomStates = null;
                _map.MarkDirtyRepaint();
                return;
            }
            _heading.text = area.Layout.Spec.Hardware.ToString().ToUpperInvariant() + "   /   구역 지도";
            _visited = new bool[area.Layout.Rooms.Count];
            _markers = new Label[_visited.Length];
            _gates = new AreaRoomGate[_visited.Length];
            _alive = new int[_visited.Length];
            _roomStates = new RoomMarkerState[_visited.Length];
            for (int i = 0; i < _markers.Length; ++i)
            {
                AreaRoom room = area.Layout.Rooms[i];
                var state = new RoomMarkerState
                {
                    Start = room.Contains(area.Layout.Start),
                    Boss = room.Contains(area.Layout.Boss),
                    Supply = area.Layout.SupplyCell.HasValue && room.Contains(area.Layout.SupplyCell.Value),
                    Challenge = area.Layout.ChallengeCell.HasValue && room.Contains(area.Layout.ChallengeCell.Value),
                    Event = area.Layout.EventCells.Count > 0 && room.Contains(area.Layout.EventCells[0]),
                    Objective = -1,
                };
                foreach (AreaCell hazard in area.Layout.Hazards)
                    if (room.Contains(hazard)) { state.Hazard = true; break; }
                for (int objective = 0; objective < area.Layout.Objectives.Count; objective++)
                    if (room.Contains(area.Layout.Objectives[objective])) state.Objective = objective;
                _roomStates[i] = state;
                Vector3 center = area.Origin + area.Layout.WorldPositionOf(room.Centre);
                foreach (AreaRoomGate gate in area.RoomGates)
                    if (gate != null && gate.Contains(center))
                    {
                        _gates[i] = gate;
                        break;
                    }
                _alive[i] = _gates[i] != null ? _gates[i].AliveCount : -1;
                _markers[i] = new Label { name = $"mapRoom{i}", pickingMode = PickingMode.Ignore };
                _markers[i].AddToClassList("area-minimap__marker");
                _map.Add(_markers[i]);
                DisplayRoom(i);
            }
            _map.Add(_destination);
            _map.Add(_player);
            PositionMarkers();
            _map.MarkDirtyRepaint();
        }

        private void DisplayRoom(int index)
        {
            ref RoomMarkerState state = ref _roomStates[index];
            bool visited = _visited[index];
            bool current = _currentRoom == index;
            string special = state.Start ? "↳" : "";
            if (state.Objective >= 0)
            {
                AreaObjectiveDevice device = _area.Devices[state.Objective];
                special = device != null && device.IsCompleted ? "✓" :
                    device != null && device.IsLit ? "+" : "!";
            }
            if (state.Supply) special = _area.Runtime.SupplyConsumed ? "✓" : "◇";
            if (state.Challenge) special = _area.Runtime.ChallengeConsumed ? "✓" :
                _phase == AreaProgressPhase.Purified ? "×" : "★";
            if (state.Event && _area.Runtime.Event != null)
                special += _area.Runtime.Event.State switch
                {
                    RoomEventState.Won => "✓",
                    RoomEventState.Lost => "",
                    _ => "◆",
                };
            bool boss = state.Boss, hazard = state.Hazard;
            if (boss)
                special = _area.BossGate.IsDefeated ? "✓" : _bossOpen ? "B" : "B×";

            // Unvisited rooms do not display counts. Retain the sentinel so an
            // off-screen kill cannot create a marker string for a hidden count.
            int displayedAlive = visited ? _alive[index] : -1;
            if (state.Initialized && state.Visited == visited && state.Current == current &&
                state.Alive == displayedAlive && state.Special == special) return;
            state.Initialized = true;
            state.Visited = visited;
            state.Current = current;
            state.Alive = displayedAlive;
            state.Special = special;
            MarkerRefreshCount++;

            // Unknown and special are independent. Do not reveal living enemy counts
            // in unexplored rooms, and never label a partially cleared room as cleared.
            string combat = visited && _alive[index] >= 0
                ? (_alive[index] == 0 ? "✓" : _alive[index].ToString()) : "";
            string glyph = (visited ? "" : "?") + special;
            if (hazard) glyph += "▲";
            if (combat.Length > 0 && !(combat == "✓" && special == "✓")) glyph += combat;
            if (glyph.Length == 0) glyph = "·";

            Label marker = _markers[index];
            SetText(marker, glyph);
            marker.EnableInClassList("area-minimap__marker--special", special == "!" || special == "+" || special == "◇" || special == "★" || special.Contains("◆") || boss || hazard);
            marker.EnableInClassList("area-minimap__marker--clear", visited && _alive[index] == 0);
            marker.EnableInClassList("area-minimap__marker--current", _currentRoom == index);
        }

        private void PositionMarkers()
        {
            if (_area == null) return;
            for (int i = 0; i < _markers.Length; ++i)
            {
                AreaRoom room = _area.Layout.Rooms[i];
                Vector2 point = Point(room.MinX + room.Width * 0.5f, room.MinY + room.Height * 0.5f);
                _markers[i].style.left = point.x - 19f;
                _markers[i].style.top = point.y - 8f;
            }
            PositionDestination();
        }

        private void PositionDestination()
        {
            if (_area == null) return;
            bool purify = _phase == AreaProgressPhase.Purification;
            bool extract = _phase == AreaProgressPhase.Purified && _canExtract;
            SetDisplay(_destination, purify || extract);
            if (!purify && !extract) return;
            AreaCell cell = purify ? _area.Layout.Purification : _area.Layout.Extraction;
            Vector2 point = Point(cell.X + 0.5f, cell.Y + 0.5f);
            SetText(_destination, purify ? "P" : "E");
            if (_destination.style.left.value.value != point.x - 8f)
                _destination.style.left = point.x - 8f;
            if (_destination.style.top.value.value != point.y - 8f)
                _destination.style.top = point.y - 8f;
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
                bool cleared = _visited[i] && _alive[i] == 0;
                painter.fillColor = cleared ? new Color(0.13f, 0.30f, 0.24f) :
                    _visited[i] ? new Color(0.15f, 0.36f, 0.43f) : new Color(0.12f, 0.18f, 0.25f);
                painter.strokeColor = i == _currentRoom ? new Color(0.80f, 0.98f, 1f) :
                    cleared ? new Color(0.35f, 0.76f, 0.52f) :
                    _visited[i] ? new Color(0.31f, 0.74f, 0.77f) : new Color(0.29f, 0.39f, 0.51f);
                painter.lineWidth = i == _currentRoom ? 2f : 1f;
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
