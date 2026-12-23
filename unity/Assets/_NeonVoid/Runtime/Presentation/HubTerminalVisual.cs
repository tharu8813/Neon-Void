using NeonVoid.Missions;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Drives a <see cref="FloorBeacon"/> for one hub terminal: its colour and emblem, and
    /// whether the player is in reach right now (<see cref="HubRuntime.IsInReach"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(FloorBeacon))]
    public sealed class HubTerminalVisual : MonoBehaviour
    {
        private HubRuntime _hub;
        private HubTerminalKind _kind;
        private FloorBeacon _beacon;

        /// <summary>Whether the ring is drawn as in reach this frame. Read by tests.</summary>
        public bool ShowingInReach => _beacon != null && _beacon.Highlighted;

        public HubTerminalKind Kind => _kind;

        public static Color ColorOf(HubTerminalKind kind)
        {
            switch (kind)
            {
                case HubTerminalKind.Mission: return new Color(0.49f, 0.92f, 1f);
                case HubTerminalKind.Growth: return new Color(0.43f, 1f, 0.63f);
                case HubTerminalKind.Database: return new Color(0.75f, 0.55f, 1f);
                case HubTerminalKind.Skills: return new Color(1f, 0.83f, 0.48f);
                default: return Color.white;
            }
        }

        private static int SidesOf(HubTerminalKind kind)
        {
            switch (kind)
            {
                case HubTerminalKind.Mission: return 3;
                case HubTerminalKind.Growth: return 4;
                case HubTerminalKind.Database: return 6;
                default: return 5;
            }
        }

        public void Configure(HubRuntime hub, HubTerminalKind kind, float reach)
        {
            _hub = hub;
            _kind = kind;
            _beacon = GetComponent<FloorBeacon>();
            _beacon.Configure(ColorOf(kind), SidesOf(kind), reach);
            _beacon.ShowHologram(StationModels.Terminal(kind, ColorOf(kind)), 1.15f, 1.5f);
        }

        private void Update()
        {
            if (_beacon == null) return;
            bool inHub = _hub != null && _hub.Flow != null && _hub.Flow.Phase == MissionFlowPhase.Hub;
            _beacon.SetState(inHub && _hub.IsInReach(_kind), false, 0f);
        }
    }
}
