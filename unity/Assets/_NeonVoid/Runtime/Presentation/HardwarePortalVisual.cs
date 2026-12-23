using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Drives a <see cref="FloorBeacon"/> for one motherboard portal: the hardware's own accent
    /// colour, the 1.5-second dwell as a filling arc, and a dimmed, still beacon once the
    /// area is purified (its portal is dead - <see cref="MotherboardDirector"/> resets it).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(FloorBeacon))]
    public sealed class HardwarePortalVisual : MonoBehaviour
    {
        private MotherboardDirector _board;
        private HardwareId _hardware;
        private FloorBeacon _beacon;

        public HardwareId Hardware => _hardware;
        public FloorBeacon Beacon => _beacon;

        public static Color ColorOf(HardwareId hardware) => AreaTerrainTheme.For(hardware).Neon;

        private static int SidesOf(HardwareId hardware)
        {
            switch (hardware)
            {
                case HardwareId.Cpu: return 4;
                case HardwareId.Gpu: return 6;
                case HardwareId.Ram: return 8;
                case HardwareId.Ssd: return 3;
                default: return 5;
            }
        }

        public void Configure(MotherboardDirector board, HardwareId hardware, float radius)
        {
            _board = board;
            _hardware = hardware;
            _beacon = GetComponent<FloorBeacon>();
            _beacon.Configure(ColorOf(hardware), SidesOf(hardware), radius, consoleSize: 1.6f);
            _beacon.ShowHologram(StationModels.Hardware(hardware), 1.05f, 1.45f);
        }

        private void Update()
        {
            if (_beacon == null || _board == null) return;
            MissionFlow flow = _board.Flow;
            bool purified = flow != null && flow.IsPurified(_hardware);
            DwellGate gate = _board.PortalDwell(_hardware);
            bool standing = gate != null && gate.IsOccupied;
            _beacon.SetState(standing, purified, standing ? gate.Progress : 0f);
        }
    }
}
