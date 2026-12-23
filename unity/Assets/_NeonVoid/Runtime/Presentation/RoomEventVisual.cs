using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// The room event on the floor: where it is accepted, which zone or node counts now, and the
    /// ring under the RAM original. Drawn at the radii the rules measure.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomEventVisual : MonoBehaviour
    {
        private static readonly Color MarkColor = new Color(1f, 0.93f, 0.62f);

        private HardwareAreaRuntime _area;
        private FloorBeacon _offer, _original;
        private FloorBeacon[] _points;
        private RoomEventState _seen;

        public static RoomEventVisual Create(Transform parent, HardwareAreaRuntime area)
        {
            var host = new GameObject("Room event");
            host.transform.SetParent(parent, false);
            var visual = host.AddComponent<RoomEventVisual>();
            visual._area = area;
            Color color = StationModels.ColorOf(StationModels.Sign.Event);
            visual._offer = visual.Beacon("Offer", area.EventPoints[0], color, RoomEvent.DraftStartRadiusUnits, 0.75f);
            visual._offer.ShowHologram(StationModels.Station(StationModels.Sign.Event), 0.95f);
            visual._points = new FloorBeacon[area.Event.UsesZone ? area.EventPoints.Count : 0];
            for (int i = 0; i < visual._points.Length; ++i)
            {
                visual._points[i] = visual.Beacon($"Point {i + 1}", area.EventPoints[i], color, area.Event.Spec.RadiusUnits, 0.05f);
                visual._points[i].gameObject.SetActive(false);
            }
            visual._original = visual.Beacon("Original", area.EventPoints[0], MarkColor, 1.15f, 0.02f);
            visual._original.gameObject.SetActive(false);
            return visual;
        }

        private FloorBeacon Beacon(string label, Vector3 at, Color color, float radius, float console)
        {
            var host = new GameObject(label);
            host.transform.SetParent(transform, false);
            host.transform.position = at;
            var beacon = host.AddComponent<FloorBeacon>();
            beacon.Configure(color, 5, radius, console);
            return beacon;
        }

        private void LateUpdate()
        {
            RoomEvent room = _area != null ? _area.Event : null;
            if (room == null) return;
            if (_seen != room.State)
            {
                _seen = room.State;
                _offer.gameObject.SetActive(_seen == RoomEventState.Offered);
                foreach (FloorBeacon point in _points)
                    point.gameObject.SetActive(room.IsRunning &&
                        (room.Spec.Kind != RoomEventKind.HoldZone || point == _points[0]));
                if (_seen == RoomEventState.Won)
                {
                    Vector3 at = _area.EventPoints[room.ActivePoint];
                    Color color = StationModels.ColorOf(StationModels.Sign.Event);
                    NeonVfx.Floor(FloorEffect.Heal, at, 4f, color, 0.8f);
                    NeonVfx.Rise(at, 2f, color, 40, 5f);
                }
            }
            if (room.State == RoomEventState.Offered)
                _offer.SetState(room.Start.IsOccupied, false, room.Start.Progress);
            for (int i = 0; i < _points.Length; ++i)
                if (room.IsRunning) _points[i].SetState(i == room.ActivePoint, i != room.ActivePoint, room.Progress);

            var original = _area.EventOriginal;
            bool marked = original != null && original.gameObject.activeInHierarchy && original.IsAlive;
            if (_original.gameObject.activeSelf != marked) _original.gameObject.SetActive(marked);
            if (!marked) return;
            _original.transform.position = FloorPoint.Under(original.transform.position);
            _original.SetState(true, false, 0f);
        }
    }
}
