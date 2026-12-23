using System.Collections.Generic;
using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Marks the floor where a room's arrivals are about to stand. Rings rather than particles,
    /// so the warning is still there with effects turned off. Reads the gate, decides nothing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArrivalVisual : MonoBehaviour
    {
        private const float MarkRadius = 1f;

        private readonly List<FloorBeacon> _marks = new List<FloorBeacon>();
        private AreaRoomGate _gate;
        private Color _color = Color.white;
        private GameAudio _audio;
        private int _shown;

        /// <summary>Marks on the floor right now. For a test.</summary>
        public int MarksShown => _shown;

        public void Configure(AreaRoomGate gate, Color color)
        {
            _gate = gate;
            _color = color;
        }

        private void OnEnable()
        {
            if (_gate == null) return;
            _gate.ArrivalWarned += OnWarned;
            _gate.Arrived += OnArrived;
        }

        private void OnDisable()
        {
            if (_gate == null) return;
            _gate.ArrivalWarned -= OnWarned;
            _gate.Arrived -= OnArrived;
        }

        private void OnWarned(IReadOnlyList<Vector3> spots, int ticks)
        {
            while (_marks.Count < spots.Count)
            {
                var host = new GameObject("Arrival mark");
                host.transform.SetParent(transform, false);
                var mark = host.AddComponent<FloorBeacon>();
                mark.Configure(_color, 3, MarkRadius, consoleSize: 0.02f);
                _marks.Add(mark);
            }
            for (int i = 0; i < _marks.Count; ++i)
            {
                bool used = i < spots.Count;
                _marks[i].gameObject.SetActive(used);
                if (used) _marks[i].transform.position = FloorPoint.Under(spots[i]);
            }
            _shown = spots.Count;
            if (_audio == null) _audio = FindFirstObjectByType<GameAudio>();
            if (_audio != null) _audio.Play(AudioCue.RegionalWarning);
        }

        private void OnArrived(IReadOnlyList<Vector3> spots)
        {
            foreach (FloorBeacon mark in _marks) mark.gameObject.SetActive(false);
            _shown = 0;
            foreach (Vector3 spot in spots)
            {
                NeonVfx.Floor(FloorEffect.Shockwave, spot, 1.8f, _color, 0.4f);
                NeonVfx.Rise(spot, 0.8f, _color, 14, 5f);
            }
        }

        private void LateUpdate()
        {
            for (int i = 0; i < _shown; ++i)
                _marks[i].SetState(true, false, _gate.WarningProgress);
        }
    }

    internal static class FloorPoint
    {
        /// <summary>An enemy's origin is this far above the floor it stands on.</summary>
        private const float BodyLift = 0.72f;

        public static Vector3 Under(Vector3 body) => body - Vector3.up * BodyLift;
    }
}
