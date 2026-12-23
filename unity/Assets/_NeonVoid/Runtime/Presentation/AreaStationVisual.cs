using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// The sign over a place in an area that has to be stood on. Reads the same dwell gates the
    /// rules tick, so the arc on the floor is the progress and not a guess at it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AreaStationVisual : MonoBehaviour
    {
        private StationModels.Sign _sign;
        private Transform _station;
        private AreaObjectiveDevice _objective;
        private HardwareAreaRuntime _area;
        private FloorBeacon _beacon;
        private bool _celebrated;

        public StationModels.Sign Sign => _sign;
        public FloorBeacon Beacon => _beacon;

        public static AreaStationVisual Create(Transform parent, Transform station, StationModels.Sign sign,
            float radius, HardwareAreaRuntime area, AreaObjectiveDevice objective = null)
        {
            // Not a child of the station: a station plate is a stretched primitive, and a sign
            // inside it would be stretched with it.
            var host = new GameObject($"{sign} sign");
            host.transform.SetParent(parent, false);
            host.transform.position = station.position;
            var visual = host.AddComponent<AreaStationVisual>();
            visual._sign = sign;
            visual._station = station;
            visual._objective = objective;
            visual._area = area;
            Color color = StationModels.ColorOf(sign);
            visual._beacon = host.AddComponent<FloorBeacon>();
            visual._beacon.Configure(color, sign == StationModels.Sign.Hold ? 6 : sign == StationModels.Sign.Sequence ? 3 : 4,
                radius, consoleSize: 0.75f);
            visual._beacon.ShowHologram(StationModels.Station(sign), 0.95f);

            var plate = station.GetComponent<Renderer>();
            if (plate != null) plate.enabled = false;
            return visual;
        }

        private void LateUpdate()
        {
            // A consumed supply or challenge switches its station off; the sign goes with it.
            bool present = _station != null && _station.gameObject.activeInHierarchy;
            if (!present)
            {
                if (_beacon.gameObject.activeSelf)
                {
                    NeonVfx.Rise(transform.position, 1.4f, StationModels.ColorOf(_sign), 26, 4f);
                    NeonVfx.Floor(FloorEffect.Shockwave, transform.position, 2.4f, StationModels.ColorOf(_sign), 0.5f);
                    gameObject.SetActive(false);
                }
                return;
            }

            bool available = true, standing = false, finished = false;
            float progress = 0f;
            MissionFlow flow = _area != null ? _area.Flow : null;
            if (_objective != null)
            {
                finished = _objective.IsCompleted || _objective.IsLit;
                standing = _objective.IsOccupied;
                progress = _objective.Dwell != null ? _objective.Dwell.Progress : 0f;
            }
            else if (_sign == StationModels.Sign.Purification)
            {
                available = flow != null && flow.AreaPhase == AreaProgressPhase.Purification;
                finished = flow != null && flow.AreaPhase == AreaProgressPhase.Purified;
                Read(_area != null ? _area.PurificationDwell : null, ref standing, ref progress);
            }
            else if (_sign == StationModels.Sign.Extraction)
            {
                available = flow != null && flow.AreaPhase == AreaProgressPhase.Purified;
                Read(_area != null ? _area.ExtractionDwell : null, ref standing, ref progress);
            }

            if (finished && !_celebrated)
            {
                _celebrated = true;
                Color color = StationModels.ColorOf(_sign);
                NeonVfx.Floor(FloorEffect.Shockwave, transform.position, 3.2f, color, 0.6f);
                NeonVfx.Rise(transform.position, 1.5f, color, 34, 4.5f);
            }
            else if (!finished)
                _celebrated = false;

            _beacon.SetState(standing && available, finished || !available, standing ? progress : 0f);
        }

        private static void Read(DwellGate gate, ref bool standing, ref float progress)
        {
            if (gate == null) return;
            standing = gate.IsOccupied;
            progress = gate.Progress;
        }
    }
}
